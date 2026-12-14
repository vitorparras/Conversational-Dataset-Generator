using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route that records the annotation of a whole item (issue 122), of the annotation function only. The domain, the author and the version of the taxonomy come from the session
/// and the start, never from the request; the core judges the label against the version in force and names the defect, and the database holds the same rules for any other way.
/// </summary>
internal static class AnnotationEndpoint
{
    internal const string Route = "/annotations";

    internal const string Defect = "defect";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Annotation);

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapPost(Route, RecordAsync).WithMetadata(Access)
            .WithName("RecordAnnotation")
            .WithTags("Anotação")
            .WithSummary("Grava a anotação de um item inteiro no domínio da sessão, sob a versão da taxonomia em vigor.")
            .Produces<RecordedAnnotation>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static async Task<IResult> RecordAsync(
        [FromBody] AnnotationAsked asked, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? annotations, [FromServices] TaxonomiesInForce kept)
    {
        if (listing is null || annotations is null)
        {
            return Results.Problem("o host serve sem banco declarado e não grava anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || kept.Of(domain.Id) is not { } loaded)
        {
            return Results.Problem("o domínio da sessão não tem taxonomia carregada; ela é carregada na partida do host", statusCode: StatusCodes.Status404NotFound);
        }

        var verdict = AnnotationCheck.Judge(loaded.Taxonomy, asked.Request());
        if (verdict.Label is not { } label)
        {
            return Results.Problem(
                "a anotação não cabe na taxonomia em vigor; nada foi gravado", statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?> { [Defect] = verdict.Defect.ToString() });
        }

        var row = RowOf(domain.Id, RequestReader.ReaderOf(context), loaded.Taxonomy.Version, asked, label);
        var result = await annotations.RecordAsync(row, context.RequestAborted);
        return result.Outcome switch
        {
            AnnotationOutcome.Recorded => Results.Created((string?)null, new RecordedAnnotation(result.Id!.Value, row.TaxonomyVersion, label.Principal, label.PrincipalDerived)),
            AnnotationOutcome.ItemNotFound => Results.Problem("o item não existe no domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound),
            AnnotationOutcome.CorrectedNotFound => Results.Problem(
                "a anotação a corrigir não existe neste item do domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound),
            AnnotationOutcome.AlreadyCorrected => Results.Problem("a anotação a corrigir já foi corrigida; nada foi gravado", statusCode: StatusCodes.Status409Conflict),
            AnnotationOutcome.NotRecorded => Results.Problem(
                "a cadeia de custódia não aceitou o evento da gravação; nada foi gravado, e a gravação pode ser repetida", statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => throw new InvalidOperationException($"Annotation outcome {result.Outcome} has no answer."),
        };
    }

    /// <summary>The row as the database keeps it: the lists one entry per line, in the order the core gave them.</summary>
    private static AnnotationRow RowOf(int domain, long author, string version, AnnotationAsked asked, AnnotationLabel label) =>
        new(domain, author, version, asked.Item)
        {
            Categories = label.Categories.Count == 0 ? null : string.Join('\n', label.Categories),
            Principal = label.Principal,
            PrincipalDerived = label.PrincipalDerived,
            AxisValues = label.AxisValues.Count == 0 ? null : string.Join('\n', label.AxisValues),
            UndecidedReason = label.UndecidedReason,
            Corrects = asked.Corrects,
        };
}
