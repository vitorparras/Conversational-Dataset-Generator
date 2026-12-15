using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route that opens the form of annotation of an item, of the annotation function only: the core keeps what this load served, the suggestion of the mechanism in force or
/// nothing, and gives the load the label is sent back with. Nothing comes marked. An item not assigned to the person, or that the domain of the session does not
/// reach, answers as an address that does not exist.
/// </summary>
internal static class MarkingFormEndpoint
{
    internal const string Route = "/annotations/form/{item}";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Annotation);

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(Route, OpenAsync).WithMetadata(Access)
            .WithName("OpenAnnotationForm")
            .WithTags("Anotação")
            .WithSummary("Abre o formulário de anotação de um item: a ficha da carga e a sugestão a mostrar, sem nada marcado.")
            .Produces<OpenedMarking>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static async Task<IResult> OpenAsync(
        long item, HttpContext context, [FromServices] DomainListing? listing, [FromServices] Annotations? store, [FromServices] Assignments? assignments, [FromServices] MarkingDesk desk)
    {
        if (listing is null || store is null || assignments is null)
        {
            return Results.Problem("o host serve sem banco declarado e não abre o formulário de anotação", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var person = RequestReader.ReaderOf(context);
        if (domain is null || desk.InForce.Of(domain.Id) is not { } loaded
            || !await assignments.IsMineAsync(domain.Id, person, item, context.RequestAborted) || !await store.ReachesAsync(person, domain.Id, item, context.RequestAborted))
        {
            return Results.Problem("o item não existe no domínio da sessão", statusCode: StatusCodes.Status404NotFound);
        }

        var suggestion = desk.Mechanism.Suggest(loaded.Taxonomy);
        var load = desk.Forms.Issue(new ServedForm(person, domain.Id, item) { Suggestion = suggestion, Version = suggestion is null ? null : desk.Mechanism.Version });
        return Results.Ok(new OpenedMarking(load, suggestion));
    }
}
