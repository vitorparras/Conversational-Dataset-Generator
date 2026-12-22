using Core.Annotation;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The taxonomy the domain of the session works under, as the start loaded it from its file: the version, the file and its digest, the categories in the order of the file, the axes
/// and the reasons for not deciding, without the examples withheld. The four functions that hold a domain reach it; it has no screen of its own.
/// </summary>
internal static class CodebookEndpoint
{
    internal const string Route = "/taxonomy";

    private static readonly ScreenAccess Access = ScreenAccess.Unlisted([.. PersonFunctions.Accepted.Where(PersonFunctions.HoldsADomain)]);

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(Route, InForceAsync).WithMetadata(Access)
            .WithName("Taxonomy")
            .WithTags("Anotação")
            .WithSummary("A taxonomia em vigor no domínio da sessão: versão, arquivo, resumo, categorias, eixos e motivos de não decidir.")
            .Produces<TaxonomyInForce>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    /// <summary>With no database there is no domain; a domain the start did not load, created after it, has none until the next start.</summary>
    private static async Task<IResult> InForceAsync(HttpContext context, [FromServices] DomainListing? listing, [FromServices] TaxonomiesInForce kept, [FromServices] CodebookDesk? desk)
    {
        if (listing is null)
        {
            return Results.Problem("o host serve sem banco declarado e não tem domínio", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        if (domain is null || kept.Of(domain.Id) is not { } loaded)
        {
            return Results.Problem("o domínio da sessão não tem taxonomia carregada; ela é carregada na partida do host", statusCode: StatusCodes.Status404NotFound);
        }

        return Results.Ok(desk is null ? loaded : loaded with { Taxonomy = (await desk.ShownAsync(domain.Id, loaded.Taxonomy, context.RequestAborted)).Shown });
    }
}
