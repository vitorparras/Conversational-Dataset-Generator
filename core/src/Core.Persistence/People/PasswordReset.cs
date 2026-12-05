using Core.Persistence.Custody;

namespace Core.Persistence.People;

/// <summary>A password set again by someone else, of which the person is told.</summary>
/// <param name="Author">Who acts: a person of the registry, or the system declared as such.</param>
/// <param name="SessionsEnded">How many sessions of the person the act ends, for the notice.</param>
public sealed record PasswordReset(CustodyAuthor Author, int SessionsEnded);
