using Core.Annotation;
using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route that records the annotation of a whole item (issue 122), of the annotation function only. The domain, the author and the version of the taxonomy come from the session
/// and the start, never from the request; the core judges the label against the version in force and names the defect, and the database holds the same rules for any other way.
/// The label comes with the load of its form, and the core derives its provenance from what that load served; a load it does not know refuses the label.
/// </summary>
internal static class MarkingEndpoint
{
    internal const string Route = "/annotations";

    internal const string Defect = "defect";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Annotation);

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapPost(Route, RecordAsync).WithMetadata(Access)
            .WithName("RecordAnnotation")
            .WithTags("Anotação")
            .WithSummary("Grava a anotação de um item inteiro no domínio da sessão, sob a versão da taxonomia em vigor.")
            .Produces<RecordedMarking>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static async Task<IResult> RecordAsync(
        [FromBody] AnnotationRequest asked, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] Assignments? assignments,
        [FromServices] MarkingDesk desk)
    {
        if (listing is null || store is null || assignments is null)
        {
            return Results.Problem("o host serve sem banco declarado e não grava anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded)
        {
            return Results.Problem("o domínio da sessão não tem taxonomia carregada; ela é carregada na partida do host", statusCode: StatusCodes.Status404NotFound);
        }

        var author = RequestReader.ReaderOf(context);
        if (!await assignments.IsMineAsync(domain.Id, author, asked.Item, context.RequestAborted))
        {
            return ItemNotFound();
        }

        if (desk.Forms.Of(asked.Load, new ServedForm(author, domain.Id, asked.Item)) is not { } served)
        {
            return await store.ReachesAsync(author, domain.Id, asked.Item, context.RequestAborted)
                ? Refused(AnnotationDefect.LoadRefused)
                : ItemNotFound();
        }

        var verdict = AnnotationCheck.Judge(loaded.Taxonomy, asked);
        if (verdict.Label is not { } label)
        {
            return Refused(verdict.Defect);
        }

        var provenance = ProvenanceRule.Of(served.Suggestion, label);
        var row = RowOf(domain.Id, author, loaded.Taxonomy.Version, asked, label) with
        {
            Provenance = StoredAs(provenance),
            SuggestionVersion = provenance == Provenance.Created ? null : served.Version
        };
        return Answer(await store.RecordAsync(row, context.RequestAborted), row, label);
    }

    // An item not assigned to the person answers as one that does not exist.
    private static ProblemHttpResult ItemNotFound() => TypedResults.Problem("o item não existe no domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound);

    private static IResult Refused(AnnotationDefect? defect) =>
        Results.Problem(
            defect == AnnotationDefect.LoadRefused
                ? "a ficha do formulário não vale para esta pessoa e este item, ou venceu; abra o formulário de novo, nada foi gravado"
                : "a anotação não cabe na taxonomia em vigor; nada foi gravado",
            statusCode: StatusCodes.Status422UnprocessableEntity,
            extensions: new Dictionary<string, object?> { [Defect] = defect.ToString() });

    private static IResult Answer(AnnotationResult result, AnnotationRow row, AnnotationLabel judged) => result.Outcome switch
    {
        AnnotationOutcome.Recorded => Results.Created((string?)null, new RecordedMarking(result.Id!.Value, row.TaxonomyVersion, judged.Principal, judged.PrincipalDerived)),
        AnnotationOutcome.ItemNotFound => ItemNotFound(),
        AnnotationOutcome.CorrectedNotFound => Results.Problem(
            "a anotação a corrigir não existe neste item do domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound),
        AnnotationOutcome.AlreadyCorrected => Results.Problem("a anotação a corrigir já foi corrigida; nada foi gravado", statusCode: StatusCodes.Status409Conflict),
        AnnotationOutcome.NotRecorded => Results.Problem(
            "a cadeia de custódia não aceitou o evento da gravação; nada foi gravado, e a gravação pode ser repetida", statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => throw new InvalidOperationException($"Annotation outcome {result.Outcome} has no answer."),
    };

    private static string StoredAs(Provenance provenance) => provenance switch
    {
        Provenance.Accepted => "accepted",
        Provenance.Corrected => "corrected",
        _ => "created",
    };

    /// <summary>The row as the database keeps it: the lists one entry per line, in the order the core gave them.</summary>
    private static AnnotationRow RowOf(int domain, long author, string version, AnnotationRequest asked, AnnotationLabel judged) =>
        new(domain, author, version, asked.Item)
        {
            Categories = judged.Categories.Count == 0 ? null : string.Join('\n', judged.Categories),
            Principal = judged.Principal,
            PrincipalDerived = judged.PrincipalDerived,
            AxisValues = judged.AxisValues.Count == 0 ? null : string.Join('\n', judged.AxisValues),
            UndecidedReason = judged.UndecidedReason,
            Corrects = asked.Corrects,
        };
}
