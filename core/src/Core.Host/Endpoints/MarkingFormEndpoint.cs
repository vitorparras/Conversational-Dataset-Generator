using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The routes that open the form of annotation of an item and of a conversation, of the annotation function only: the core keeps what this load served, the suggestion of the
/// mechanism in force, when the campaign open shows one, or nothing, and gives the load the label is sent back with. Nothing comes marked. The form of an item is opened before its text is read: a span is measured on
/// the text as it was when the form opened, and refused if it changed since. An item not assigned to the person, a conversation with no item assigned to them, or what the domain of
/// the session does not reach, answers as an address that does not exist.
/// </summary>
internal static class MarkingFormEndpoint
{
    internal const string Route = "/annotations/form/{item}";

    internal const string BatchRoute = "/annotations/form/conversation/{conversation}";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Annotation);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        Declare(endpoints.MapGet(Route, OfItemAsync), "OpenAnnotationForm", "Abre o formulário de anotação de um item: a ficha da carga e a sugestão a mostrar, sem nada marcado.");
        Declare(
            endpoints.MapGet(BatchRoute, OfBatchAsync), "OpenConversationAnnotationForm",
            "Abre o formulário de anotação do material inteiro, conversa ou documento com mais de uma parte: a ficha da carga e a sugestão a mostrar, sem nada marcado.");
    }

    private static void Declare(RouteHandlerBuilder route, string name, string summary) =>
        _ = route.WithMetadata(Access)
            .WithName(name)
            .WithTags("Anotação")
            .WithSummary(summary)
            .Produces<OpenedMarking>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static Task<IResult> OfItemAsync(
        long item, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] Assignments? assignments,
        [FromServices] Campaigns? campaigns, [FromServices] MarkingDesk desk) =>
        OpenAsync((item, null), context, listing, (store, assignments, campaigns), desk);

    private static Task<IResult> OfBatchAsync(
        [FromRoute(Name = "conversation")] long batch, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store,
        [FromServices] Assignments? assignments, [FromServices] Campaigns? campaigns, [FromServices] MarkingDesk desk) =>
        OpenAsync((null, batch), context, listing, (store, assignments, campaigns), desk);

    private static async Task<IResult> OpenAsync(
        (long? Item, long? Batch) asked, HttpContext context, DomainListing? listing, (Annotations? Store, Assignments? Assignments, Campaigns? Campaigns) kept, MarkingDesk desk)
    {
        if (listing is null || kept is not ({ } store, { } assignments, { } campaigns))
        {
            return Results.Problem("o host serve sem banco declarado e não abre o formulário de anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded)
        {
            return NotFound();
        }

        var target = new ServedForm(RequestReader.ReaderOf(context), domain.Id, asked.Item, asked.Batch);
        if (!await MarkingTarget.IsMineAsync(store, assignments, target, context.RequestAborted))
        {
            return NotFound();
        }

        var clearance = asked.Item is null ? null : await store.ClearanceOfAsync(target.Reader, target.Domain, asked.Item.Value, context.RequestAborted);
        var open = await campaigns.CurrentAsync(new CampaignAct(target.Domain, target.Reader), context.RequestAborted);
        var suggestion = open is { Suggests: true } ? desk.Mechanism.Suggest(loaded.Taxonomy) : null;
        var load = desk.Forms.Issue(target with
        {
            Suggestion = suggestion,
            Version = suggestion is null ? null : desk.Mechanism.Version,
            Clearance = clearance,
            Campaign = open?.Id,
        });
        return Results.Ok(new OpenedMarking(load, suggestion));
    }

    private static IResult NotFound() => Results.Problem("o item ou a conversa não existe no domínio da sessão", statusCode: StatusCodes.Status404NotFound);
}
