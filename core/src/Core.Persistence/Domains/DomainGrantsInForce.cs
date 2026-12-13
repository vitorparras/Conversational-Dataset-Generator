namespace Core.Persistence.Domains;

/// <summary>What the gate reads of a person at each request, in one reading: the domains granted and how long ago the last revocation that cut an access of theirs was.</summary>
/// <param name="Domains">The domains granted, valid and not revoked, the oldest grant first.</param>
/// <param name="SinceLastCut">
/// How long ago, by the clock of the database, the last revocation of a grant of the person that was not a renewal was, so the server measures it back on its own clock and no two clocks
/// meet; none when no grant of theirs was ever revoked.
/// </param>
public sealed record DomainGrantsInForce(IReadOnlyList<GrantedDomain> Domains, TimeSpan? SinceLastCut);
