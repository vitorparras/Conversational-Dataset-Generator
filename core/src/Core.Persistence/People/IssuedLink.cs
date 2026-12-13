namespace Core.Persistence.People;

/// <summary>The answer to issuing a link: how it ended, and the code of the link, which leaves here once and is kept nowhere; null when nothing was issued.</summary>
/// <param name="Result">How the issue ended.</param>
/// <param name="Code">The code the link carries; only its digest stays in the database.</param>
public sealed record IssuedLink(PersonResult Result, string? Code);
