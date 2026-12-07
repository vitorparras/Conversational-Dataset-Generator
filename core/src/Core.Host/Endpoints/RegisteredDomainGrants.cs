using Core.Persistence.Domains;

namespace Core.Host.Endpoints;

/// <summary>
/// The source of grants of production (#1091): the domains granted to the person in the table of the grants, valid and not revoked, read again at each request so a revocation cuts at once.
/// </summary>
internal sealed class RegisteredDomainGrants : DomainGrants
{
    private readonly DomainGrantRegistry registry;

    internal RegisteredDomainGrants(DomainGrantRegistry registry)
    {
        this.registry = registry;
    }

    internal override async Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken) =>
        await registry.GrantedToAsync(entered, cancellationToken).ConfigureAwait(false);
}
