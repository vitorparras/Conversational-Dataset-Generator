namespace Core.Persistence.Domains;

/// <summary>What the gate reads of a person at each request, in one reading: the domains granted and the last revocation that cut an access of theirs.</summary>
/// <param name="Domains">The domains granted, valid and not revoked, the oldest grant first.</param>
/// <param name="LastCut">The instant of the last revocation of a grant of the person that was not a renewal; none when no grant of theirs was ever revoked.</param>
public sealed record DomainGrantsInForce(IReadOnlyList<GrantedDomain> Domains, DateTimeOffset? LastCut);
