namespace Core.Persistence.Domains;

/// <summary>One grant of a person as the own account shows it (#596), in force, expired or revoked.</summary>
/// <param name="Domain">The name of the domain granted.</param>
/// <param name="Function">The function held in the domain: the one of the grant, or, for a grant written before grants declared one, the one of the registry.</param>
/// <param name="ExpiresAt">When the term ends: the beginning of the day after the last one granted.</param>
/// <param name="RevokedAt">When the grant was revoked; none while it was not.</param>
/// <param name="Purpose">The purpose declared; none for a grant written before grants declared one.</param>
/// <param name="TermReference">The reference to the term; none for a grant written before grants declared one.</param>
/// <param name="Expired">Whether the term had ended when the grant was read, by the clock of the database.</param>
public sealed record PersonGrant(string Domain, string Function, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, string? Purpose, string? TermReference, bool Expired);
