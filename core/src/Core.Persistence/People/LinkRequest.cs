namespace Core.Persistence.People;

/// <summary>A reset of the password of a person by a link.</summary>
/// <param name="PersonId">The person whose password stops.</param>
/// <param name="AuthorId">The person of the administration who resets it.</param>
/// <param name="SessionsEnded">How many sessions of the person the reset ends, for the notice and the chain.</param>
/// <param name="Via">The way the link goes.</param>
public sealed record LinkRequest(long PersonId, long AuthorId, int SessionsEnded, LinkVia Via);
