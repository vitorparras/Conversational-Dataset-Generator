using Core.Annotation;
using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route that records the annotation of an item, of a span of it or of a conversation, of the annotation function only. The domain, the author and the version of the taxonomy come from the session
/// and the start, never from the request; the core judges the label against the version in force and names the defect, and the database holds the same rules for any other way.
/// The label comes with the load of its form, and the core derives its provenance from what that load served; a load it does not know refuses the label.
/// A span comes in the indexes of the browser and is measured here on the text of the item, read and recorded as any reading, and is refused when the text changed since the form.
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
            .WithSummary("Grava a anotação de um item, de um trecho dele ou de uma conversa, no domínio da sessão, sob a versão da taxonomia em vigor.")
            .Produces<RecordedMarking>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static async Task<IResult> RecordAsync(
        [FromBody] AnnotationRequest asked, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] Assignments? assignments,
        [FromServices] ReadingDesk? reading, [FromServices] MarkingDesk desk)
    {
        if (listing is null || store is null || assignments is null || reading is null)
        {
            return Results.Problem("o host serve sem banco declarado e não grava anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded)
        {
            return Results.Problem("o domínio da sessão não tem taxonomia carregada; ela é carregada na partida do host", statusCode: StatusCodes.Status404NotFound);
        }

        if (AnnotationCheck.TargetDefect(asked) is { } unclear)
        {
            return Refused(unclear);
        }

        var target = new ServedForm(RequestReader.ReaderOf(context), domain.Id, asked.Item, asked.Conversation);
        if (!await MarkingTarget.IsMineAsync(store, assignments, target, context.RequestAborted))
        {
            return TargetNotFound();
        }

        if (desk.Forms.Of(asked.Load, target) is not { } served)
        {
            return Refused(AnnotationDefect.LoadRefused);
        }

        var verdict = AnnotationCheck.Judge(loaded.Taxonomy, asked);
        if (verdict.Label is not { } label)
        {
            return Refused(verdict.Defect);
        }

        var (span, misplaced) = asked.Span is { } selected ? await MarkingTarget.SpanAsync(reading, served, selected, context.RequestAborted) : (null, null);
        if (asked.Span is not null && span is null)
        {
            return misplaced is null ? TextNotOpened() : Refused(misplaced);
        }

        var row = RowOf(served, loaded.Taxonomy.Version, asked, label) with { Span = span };
        return Answer(await store.RecordAsync(row, context.RequestAborted), row, label);
    }

    private static IResult Refused(AnnotationDefect? defect) =>
        Results.Problem(
            ReasonOf(defect),
            statusCode: StatusCodes.Status422UnprocessableEntity,
            extensions: new Dictionary<string, object?> { [Defect] = defect.ToString() });

    private static string ReasonOf(AnnotationDefect? defect) => defect switch
    {
        AnnotationDefect.LoadRefused => "a ficha do formulário não vale para esta pessoa e este alvo, ou venceu; abra o formulário de novo, nada foi gravado",
        AnnotationDefect.TargetUnclear => "a anotação recai sobre um item, um trecho de um item ou uma conversa, e só um deles; nada foi gravado",
        AnnotationDefect.SpanNotAdmitted => "a forma deste item não admite anotação de trecho; nada foi gravado",
        AnnotationDefect.SpanOutside or AnnotationDefect.SpanInverted or AnnotationDefect.SpanInsidePair =>
            "os limites do trecho não marcam um pedaço inteiro do texto; selecione de novo, nada foi gravado",
        AnnotationDefect.TextChanged => "o texto do item mudou depois que o formulário foi aberto; abra o formulário de novo, nada foi gravado",
        _ => "a anotação não cabe na taxonomia em vigor; nada foi gravado",
    };

    private static IResult TextNotOpened() =>
        Results.Problem("o texto do item não pôde ser aberto para conferir o trecho; nada foi gravado", statusCode: StatusCodes.Status503ServiceUnavailable);

    // A target not assigned to the person answers as one that does not exist.
    private static IResult TargetNotFound() =>
        Results.Problem("o item ou a conversa não existe no domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound);

    private static IResult Answer(AnnotationResult result, AnnotationRow row, AnnotationLabel judged) => result.Outcome switch
    {
        AnnotationOutcome.Recorded => Results.Created((string?)null, new RecordedMarking(result.Id!.Value, row.TaxonomyVersion, judged.Principal, judged.PrincipalDerived)),
        AnnotationOutcome.ItemNotFound => TargetNotFound(),
        AnnotationOutcome.TextChanged => Refused(AnnotationDefect.TextChanged),
        AnnotationOutcome.CorrectedNotFound => Results.Problem(
            "a anotação a corrigir não existe neste alvo do domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound),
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

    /// <summary>The row as the database keeps it: the lists one entry per line, in the order the core gave them, and the provenance the load gives the label.</summary>
    private static AnnotationRow RowOf(ServedForm served, string version, AnnotationRequest asked, AnnotationLabel judged)
    {
        var provenance = ProvenanceRule.Of(served.Suggestion, judged);
        return new(served.Domain, served.Reader, version, served.Item)
        {
            BatchId = served.Batch,
            Categories = judged.Categories.Count == 0 ? null : string.Join('\n', judged.Categories),
            Principal = judged.Principal,
            PrincipalDerived = judged.PrincipalDerived,
            AxisValues = judged.AxisValues.Count == 0 ? null : string.Join('\n', judged.AxisValues),
            UndecidedReason = judged.UndecidedReason,
            Corrects = asked.Corrects,
            Provenance = StoredAs(provenance),
            SuggestionVersion = provenance == Provenance.Created ? null : served.Version,
        };
    }
}
