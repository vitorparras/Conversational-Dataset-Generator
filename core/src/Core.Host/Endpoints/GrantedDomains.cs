using Core.Persistence.Domains;

namespace Core.Host.Endpoints;

/// <summary>From the names the grants and the selector of the header use to the identifiers the readings of the content take, in one place for every screen that needs them.</summary>
internal static class GrantedDomains
{
    /// <summary>The domains with the names given, by identifier, as the listing has them; a name no domain has is left out, and one that differs only in case is another name.</summary>
    /// <param name="listing">The listing of the domains.</param>
    /// <param name="names">The names, as the grants give them.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static Task<Dictionary<int, string>> OfAsync(DomainListing listing, IEnumerable<string> names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(names);
        return FindingAsync(listing, names, cancellationToken);
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    /// <param name="listing">The listing of the domains.</param>
    /// <param name="name">The name, as the gate of the screens chose it.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<int?> IdOfAsync(DomainListing listing, string name, CancellationToken cancellationToken) =>
        (await OfAsync(listing, [name], cancellationToken).ConfigureAwait(false)).Keys.Select(id => (int?)id).FirstOrDefault();

    /// <summary>The domains granted to the one who entered a screen, by identifier, as the gate of the screens read them for the request; none when the gate read nothing.</summary>
    /// <param name="listing">The listing of the domains.</param>
    /// <param name="context">The request of the screen.</param>
    internal static Task<Dictionary<int, string>> OfScreenAsync(DomainListing listing, HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return OfAsync(listing, (context.Features.Get<ScreenReach>() ?? ScreenReach.Nothing).Granted, context.RequestAborted);
    }

    private static async Task<Dictionary<int, string>> FindingAsync(DomainListing listing, IEnumerable<string> names, CancellationToken cancellationToken)
    {
        var wanted = names.ToHashSet(StringComparer.Ordinal);
        var listed = await listing.ListAsync(cancellationToken).ConfigureAwait(false);
        return listed.Where(domain => wanted.Contains(domain.Name)).ToDictionary(domain => domain.Id, domain => domain.Name);
    }
}
