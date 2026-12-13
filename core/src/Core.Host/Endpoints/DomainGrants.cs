using Core.Persistence.Domains;

namespace Core.Host.Endpoints;

/// <summary>
/// The one source of the domains granted to whoever entered, registered as a service so that the source of the table (#1091) is the only one a screen or the gate sees.
/// The gate asks it once for the request, with the person of the session. A test host registers its own and fills it.
/// </summary>
internal abstract class DomainGrants
{
    /// <summary>No domain: a sequence of none, written so because the analyzer turns an empty array into an expression of collection, which core/src does not take.</summary>
    internal static IEnumerable<string> None { get; } = Enumerable.Repeat(string.Empty, 0);

    /// <summary>The names of the domains granted to the person, in the order the selector lists them; the first is the active one until the person chooses another.</summary>
    /// <param name="entered">The identifier of the one who entered, the person of the session.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal abstract Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken);

    /// <summary>
    /// The domains granted to the person with the function held in each, in the order of <see cref="GrantedToAsync"/>, and the last revocation of a grant of theirs, which ends a
    /// session opened before it; a source that knows no function gives the one of the registry, and one that knows no revocation gives none.
    /// </summary>
    /// <param name="entered">The identifier of the one who entered, the person of the session.</param>
    /// <param name="registered">The function of the person in the registry.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal virtual async Task<DomainGrantsInForce> InForceAsync(long entered, string registered, CancellationToken cancellationToken) =>
        new((await GrantedToAsync(entered, cancellationToken).ConfigureAwait(false)).Select(name => new GrantedDomain(name, registered)).ToList(), SinceLastCut: null);

    /// <summary>Every grant of the person, in force, expired and revoked, for the own account (#596); a source that keeps no history gives none.</summary>
    /// <param name="entered">The identifier of the one who entered, the person of the session.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal virtual Task<IReadOnlyList<PersonGrant>> OwnAsync(long entered, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PersonGrant>>(Array.Empty<PersonGrant>());
}
