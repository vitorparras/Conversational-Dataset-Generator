namespace Core.Persistence.People;

/// <summary>The grant a notice of its end tells about.</summary>
/// <param name="Domain">The name of the domain.</param>
/// <param name="Person">The name of use of the person granted.</param>
/// <param name="Function">The function held in the domain.</param>
/// <param name="GrantedAt">When the grant was written, the beginning of its period.</param>
/// <param name="ExpiresAt">When the term ends: the beginning of the day after the last one granted.</param>
/// <param name="Purpose">The purpose declared; none for a grant written before grants declared one.</param>
public sealed record EndingGrant(string Domain, string Person, string Function, DateTimeOffset GrantedAt, DateTimeOffset ExpiresAt, string? Purpose);
