namespace Core.Persistence.Domains;

/// <summary>The grant a reading is done under, as the transaction of that reading found it.</summary>
/// <param name="Id">The number of the grant, which the event of the reading names.</param>
/// <param name="Term">The reference of the term of the grant; null for a grant written before grants declared one.</param>
internal sealed record GrantInForce(long Id, string? Term);
