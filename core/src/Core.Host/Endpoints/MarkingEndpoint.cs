using Core.Annotation;
using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route that records the annotation of an item, of its spans or of a conversation, of the annotation function only. The domain, the author and the version of the taxonomy come from the session
/// and the start, never from the request; the core judges the label against the version in force and names the defect, and the database holds the same rules for any other way.
/// The label comes with the load of its form, and the core derives its provenance from what that load served; a load it does not know refuses the label.
/// The spans of an item come together, which may be none, in the indexes of the browser; they are measured here on its text, read and recorded as any reading, and one refused refuses all.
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
            .WithSummary("Grava a anotação de um item, dos trechos dele ou de uma conversa, no domínio da sessão, sob a versão da taxonomia em vigor e com o conjunto por apoio.")
            .Produces<RecordedMarking>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static async Task<IResult> RecordAsync(
        [FromBody] AnnotationRequest asked, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] WorkList? queue,
        [FromServices] ReadingDesk? reading, [FromServices] MarkingDesk desk)
    {
        if (listing is null || store is null || queue is null || reading is null)
        {
            return Results.Problem("o host serve sem banco declarado e não grava anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded)
        {
            return Results.Problem("o domínio da sessão não tem taxonomia carregada; ela é carregada na partida do host", statusCode: StatusCodes.Status404NotFound);
        }

        if (asked.Support is not null)
        {
            return Refused(AnnotationDefect.SupportNotAdmitted);
        }

        var target = new ServedForm(RequestReader.ReaderOf(context), domain.Id, asked.Item, asked.Conversation);
        var answer = await MarkingRecording.RecordAsync(new MarkingParts(store, queue, reading, desk.Forms, loaded.Taxonomy), target, asked, context.RequestAborted);
        if (answer.Defect is { } defect)
        {
            return defect == AnnotationDefect.UnknownCategory ? Refused(defect, AnnotationCheck.UnknownCategoryReason(loaded.Taxonomy, domain.Name, asked)) : Refused(defect);
        }

        return answer.Result is { } result ? Answer(result, answer) : TextNotOpened();
    }

    private static IResult Refused(AnnotationDefect defect) => Refused(defect, ReasonOf(defect));

    private static IResult Refused(AnnotationDefect defect, string reason) =>
        Results.Problem(
            reason,
            statusCode: StatusCodes.Status422UnprocessableEntity,
            extensions: new Dictionary<string, object?> { [Defect] = defect.ToString() });

    private static string ReasonOf(AnnotationDefect defect) => defect switch
    {
        AnnotationDefect.LoadRefused => "a ficha do formulário não vale para esta pessoa e este alvo, ou venceu; abra o formulário de novo, nada foi gravado",
        AnnotationDefect.TargetUnclear => "a anotação recai sobre um item, os trechos de um item ou uma conversa, e só um deles; nada foi gravado",
        AnnotationDefect.SpanNotAdmitted => "a forma deste item não admite anotação de trecho; nada foi gravado",
        AnnotationDefect.SpanOutside or AnnotationDefect.SpanInverted or AnnotationDefect.SpanInsidePair =>
            "os limites do trecho não marcam um pedaço inteiro do texto; selecione de novo, nada foi gravado",
        AnnotationDefect.SupportNotAdmitted => "o apoio se marca só na tela de anotação; tire o campo support e a anotação grava o conjunto por apoio, nada foi gravado",
        AnnotationDefect.SpanMissing => "sequência rotulada se anota por trecho; envie o campo spans, vazio se não há trecho a marcar; nada foi gravado",
        AnnotationDefect.SpanRepeated => "dois trechos têm os mesmos limites; envie um só com todas as categorias dele, nada foi gravado",
        AnnotationDefect.SpanCorrected => "a leitura por trecho não corrige outra anotação; tire o campo corrects, nada foi gravado",
        AnnotationDefect.LabelOutsideSpans => "categoria, principal, empate e eixo vão dentro de cada trecho; nada foi gravado",
        AnnotationDefect.TooManySpans => $"a leitura de um item tem no máximo {SpanReadingCheck.MostSpans} trechos; nada foi gravado",
        AnnotationDefect.TextChanged => "o texto do item mudou depois que o formulário foi aberto; abra o formulário de novo, nada foi gravado",
        _ => "a anotação não cabe na taxonomia em vigor; nada foi gravado",
    };

    private static IResult TextNotOpened() =>
        Results.Problem("o texto do item não pôde ser aberto para conferir os trechos; nada foi gravado", statusCode: StatusCodes.Status503ServiceUnavailable);

    // A target not assigned to the person answers as one that does not exist.
    private static IResult TargetNotFound() =>
        Results.Problem("o item ou a conversa não existe no domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status404NotFound);

    private static IResult Answer(AnnotationResult result, MarkingAnswer answer) => result.Outcome switch
    {
        AnnotationOutcome.Recorded when answer.Row is { } row =>
            Results.Created((string?)null, new RecordedMarking(result.Id!.Value, row.TaxonomyVersion, row.Principal, row.PrincipalDerived, answer.Spans)),
        AnnotationOutcome.ItemNotFound => TargetNotFound(),
        AnnotationOutcome.TextChanged => Refused(AnnotationDefect.TextChanged),
        AnnotationOutcome.SpanRequired => Refused(AnnotationDefect.SpanMissing),
        AnnotationOutcome.NoOpenCampaign => Results.Problem("nenhuma campanha está aberta no domínio da sessão; nada foi gravado", statusCode: StatusCodes.Status409Conflict),
        AnnotationOutcome.OtherCampaign => Results.Problem(
            "o formulário foi aberto em outra campanha; abra o formulário de novo, nada foi gravado", statusCode: StatusCodes.Status409Conflict),
        AnnotationOutcome.CorrectedNotFound => Results.Problem(
            "a anotação a corrigir não existe neste alvo da campanha aberta; nada foi gravado", statusCode: StatusCodes.Status404NotFound),
        AnnotationOutcome.AlreadyCorrected => Results.Problem("a anotação a corrigir já foi corrigida; nada foi gravado", statusCode: StatusCodes.Status409Conflict),
        AnnotationOutcome.NotRecorded => Results.Problem(
            "a cadeia de custódia não aceitou o evento da gravação; nada foi gravado, e a gravação pode ser repetida", statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => throw new InvalidOperationException($"Annotation outcome {result.Outcome} has no answer."),
    };
}
