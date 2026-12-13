using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// The source of grants of production (#1091): the domains granted to the person in the table of the grants, valid and not revoked, read again at each request so a revocation cuts at once.
/// </summary>
internal sealed class RegisteredDomainGrants : DomainGrants
{
    private readonly DomainGrantRegistry registry;

    internal RegisteredDomainGrants(NpgsqlDataSource source)
    {
        registry = new DomainGrantRegistry(source);
    }

    internal override async Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken) =>
        (await registry.GrantedToAsync(entered, cancellationToken).ConfigureAwait(false)).Select(granted => granted.Name);

    /// <summary>The domains granted with the function of each grant, or the one of the registry for a grant from before the function, as the table reads them.</summary>
    internal override Task<IReadOnlyList<GrantedDomain>> GrantsToAsync(long entered, string registered, CancellationToken cancellationToken) =>
        registry.GrantedToAsync(entered, cancellationToken);
}
