using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// The source of grants of production (#1091): the domains granted to the person in the table of the grants, valid and not revoked, read again at each request so a revocation cuts at once,
/// and a session opened before the last revocation ends.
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

    /// <summary>
    /// The domains granted with the function of each grant, or the one of the registry for a grant from before the function, and the last revocation that was not a renewal,
    /// by the screen or by the command, read in the one query.
    /// </summary>
    internal override Task<DomainGrantsInForce> InForceAsync(long entered, string registered, CancellationToken cancellationToken) =>
        registry.InForceAsync(entered, cancellationToken);

    internal override Task<IReadOnlyList<PersonGrant>> OwnAsync(long entered, CancellationToken cancellationToken) => registry.OfPersonAsync(entered, cancellationToken);
}
