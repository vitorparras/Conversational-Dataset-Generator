using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The routes that open the form of annotation of an item and of a conversation, of the annotation function only: the core keeps what this load served, the suggestion of the
/// mechanism in force or nothing, and gives the load the label is sent back with. Nothing comes marked. The form of an item is opened before its text is read: a span is measured on
/// the text as it was when the form opened, and refused if it changed since. An item or a conversation the domain of the session does not reach answers as an address that does not exist.
/// </summary>
internal static class MarkingFormEndpoint
{
    internal const string Route = "/annotations/form/{item}";

    internal const string ConversationRoute = "/annotations/form/conversation/{conversation}";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Annotation);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        Declare(endpoints.MapGet(Route, OfItemAsync), "OpenAnnotationForm", "Abre o formulário de anotação de um item: a ficha da carga e a sugestão a mostrar, sem nada marcado.");
        Declare(
            endpoints.MapGet(ConversationRoute, OfConversationAsync), "OpenConversationAnnotationForm",
            "Abre o formulário de anotação de uma conversa inteira: a ficha da carga e a sugestão a mostrar, sem nada marcado.");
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

    private static Task<IResult> OfItemAsync(long item, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] MarkingDesk desk) =>
        OpenAsync((item, null), context, listing, store, desk);

    private static Task<IResult> OfConversationAsync(
        long conversation, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] MarkingDesk desk) =>
        OpenAsync((null, conversation), context, listing, store, desk);

    private static async Task<IResult> OpenAsync((long? Item, long? Conversation) asked, HttpContext context, DomainListing? listing, Annotations? store, MarkingDesk desk)
    {
        if (listing is null || store is null)
        {
            return Results.Problem("o host serve sem banco declarado e não abre o formulário de anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded)
        {
            return NotFound();
        }

        var target = new ServedForm(RequestReader.ReaderOf(context), domain.Id, asked.Item, asked.Conversation);
        if (!await MarkingTarget.ReachesAsync(store, target, context.RequestAborted))
        {
            return NotFound();
        }

        var clearance = asked.Item is null ? null : await store.ClearanceOfAsync(target.Reader, target.Domain, asked.Item.Value, context.RequestAborted);
        var suggestion = desk.Mechanism.Suggest(loaded.Taxonomy);
        var load = desk.Forms.Issue(target with
        {
            Suggestion = suggestion,
            Version = suggestion is null ? null : desk.Mechanism.Version,
            Clearance = clearance
        });
        return Results.Ok(new OpenedMarking(load, suggestion));
    }

    private static IResult NotFound() => Results.Problem("o item ou a conversa não existe no domínio da sessão", statusCode: StatusCodes.Status404NotFound);
}
