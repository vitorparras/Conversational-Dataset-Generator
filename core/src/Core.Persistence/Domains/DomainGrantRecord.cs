namespace Core.Persistence.Domains;

/// <summary>One grant of a domain as the list of the grants shows it, valid, expired or revoked.</summary>
/// <param name="Id">The identifier of the grant.</param>
/// <param name="Person">The name of the person granted.</param>
/// <param name="Function">The function held in the domain: the one of the grant, or, for a grant written before grants declared one, the one of the registry.</param>
/// <param name="GrantedAt">When the grant was written, the beginning of its period.</param>
/// <param name="ExpiresAt">When the term ends: the beginning of the day after the last one granted.</param>
/// <param name="RevokedAt">When the grant was revoked; none while it was not.</param>
/// <param name="Purpose">The purpose declared; none for a grant written before grants declared one.</param>
/// <param name="TermReference">The reference to the term; none for a grant written before grants declared one.</param>
/// <param name="Renewed">Whether the revocation was a renewal: a new grant of the person in the domain begins at the instant this one was revoked, as the cut of sessions judges it.</param>
public sealed record DomainGrantRecord(
    long Id, string Person, string Function, DateTimeOffset GrantedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, string? Purpose, string? TermReference, bool Renewed = false);
