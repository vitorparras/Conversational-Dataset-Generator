using Core.Annotation;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the taxonomy (K3 of #613), for the four functions that hold a domain: the taxonomy the start loaded for the domain of work, its version and since when it is in force, the decisions of criterion and the glossary.
/// It only reads: the taxonomy changes by its versioned file, and the curation records a decision or an entry on a page of its own. The search of the glossary is posted, so that what is searched, which may come from
/// the material, is in no address. It reads no material, so it records no reading. With no domain granted it is empty and says why.
/// </summary>
internal static class CodebookScreensEndpoint
{
    private const int Place = 28;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        string[] functions = [.. PersonFunctions.Accepted.Where(PersonFunctions.HoldsADomain)];
        _ = endpoints.MapGet(ScreenPaths.Codebook, ShowAsync).WithMetadata(ScreenAccess.OfFunction(CodebookScreen.Title, Place, functions));
        _ = endpoints.MapPost(ScreenPaths.Codebook, ShowAsync).WithMetadata(ScreenAccess.WithoutEntry(functions));
        CriteriaScreensEndpoint.Map(endpoints);
        GlossaryScreensEndpoint.Map(endpoints);
    }

    private static async Task<IResult> ShowAsync(HttpContext context, [AsParameters] Sources sources)
    {
        var (listing, versions, kept, desk) = sources;
        if (listing is null || versions is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var loaded = domain is null ? null : kept.Of(domain.Id);
        var since = domain is not null && loaded is not null
            ? await versions.LoadedAtAsync(ContentActor.Person(RequestReader.ReaderOf(context)), domain.Id, loaded.Taxonomy.Version, context.RequestAborted)
            : null;
        var decisions = domain is not null && desk is not null ? await desk.ReadCriteriaAsync(RequestReader.ReaderOf(context), domain.Id, context.RequestAborted) : null;
        var (shown, withheld) = domain is not null && loaded is not null && desk is not null
            ? await desk.ShownAsync(domain.Id, loaded.Taxonomy, context.RequestAborted)
            : (loaded?.Taxonomy, []);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CodebookScreen.Domain)] = domain?.Name,
            [nameof(CodebookScreen.Codebook)] = shown,
            [nameof(CodebookScreen.Withheld)] = withheld,
            [nameof(CodebookScreen.Since)] = since,
            [nameof(CodebookScreen.Criteria)] = new CriteriaList.View(decisions, context.Request.Query.ContainsKey(CriteriaList.ReplacedKey)),
            [nameof(CodebookScreen.Glossary)] = domain is null ? null : await GlossaryScreensEndpoint.ConsultedAsync(context, desk, domain.Id),
            [nameof(CodebookScreen.RecordsEntries)] = GlossaryScreensEndpoint.IsReachedBy(context),
        };
        return ScreenResult.Of(context, typeof(CodebookScreen), CodebookScreen.Title, screen);
    }

    // What the screen reads; a host without the desk shows the taxonomy and says that the decisions and the glossary could not be read.
    internal sealed record Sources(
        [FromServices] DomainListing? Listing, [FromServices] TaxonomyVersions? Versions, [FromServices] TaxonomiesInForce Kept, [FromServices] CodebookDesk? Desk);
}
