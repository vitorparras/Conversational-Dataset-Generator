namespace Core.Agreement;

/// <summary>What a draw is redone from: its seed, and the name each item goes by in it.</summary>
/// <param name="Value">The seed, in lowercase hexadecimal.</param>
/// <param name="Names">The name of each item: the code drawn for it or, in a campaign opened before the items had one, its number.</param>
public sealed record DrawSeed(string Value, IReadOnlyDictionary<long, string> Names);
