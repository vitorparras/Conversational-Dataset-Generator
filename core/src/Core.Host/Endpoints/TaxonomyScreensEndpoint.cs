using Core.Annotation;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the taxonomy (K3 of #613), for the four functions that hold a domain: the taxonomy the start loaded for the domain of work, its version and since when it is in force.
/// It only reads: the taxonomy changes by its versioned file. It reads no material, so it records no reading. With no domain granted it is empty and says why.
/// </summary>
internal static class TaxonomyScreensEndpoint
{
    private const int Place = 28;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.Taxonomy, ShowAsync)
            .WithMetadata(ScreenAccess.OfFunction(TaxonomyScreen.Title, Place, [.. PersonFunctions.Accepted.Where(PersonFunctions.HoldsADomain)]));

    private static async Task<IResult> ShowAsync(HttpContext context, [FromServices] DomainListing? listing, [FromServices] TaxonomyVersions? versions, [FromServices] TaxonomiesInForce kept)
    {
        if (listing is null || versions is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var loaded = domain is null ? null : kept.Of(domain.Id);
        var since = domain is not null && loaded is not null
            ? await versions.LoadedAtAsync(ContentActor.Person(RequestReader.ReaderOf(context)), domain.Id, loaded.Taxonomy.Version, context.RequestAborted)
            : null;
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(TaxonomyScreen.Domain)] = domain?.Name,
            [nameof(TaxonomyScreen.Taxonomy)] = loaded?.Taxonomy,
            [nameof(TaxonomyScreen.Since)] = since,
        };
        return ScreenResult.Of(context, typeof(TaxonomyScreen), TaxonomyScreen.Title, screen);
    }
}
