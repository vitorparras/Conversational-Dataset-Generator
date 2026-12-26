namespace Core.Persistence.Content.Campaigning;

/// <summary>The arithmetic of the draw, brought by who composes the application: here it is only asked and written down.</summary>
/// <param name="Split">The items of each person, in the order they read them, from the seed, the code of each person, who read each item before, the percentage two people read and the name each item is drawn by.</param>
/// <param name="Pairable">How many items two people can read, from how many people there are and who read each item before.</param>
/// <param name="LargestShare">The largest percentage that opens, from how many items two people can read and how many there are.</param>
/// <param name="Returning">The items that come back to a person, in order, from the seed, their code, what was drawn for them, the percentage that comes back and the name each item is drawn by.</param>
public sealed record CampaignDrawing(
    Func<string, IReadOnlyDictionary<long, string>, IReadOnlyDictionary<long, IReadOnlySet<long>>, int, IReadOnlyDictionary<long, string>, IReadOnlyDictionary<long, IReadOnlyList<long>>> Split,
    Func<int, IReadOnlyDictionary<long, IReadOnlySet<long>>, int> Pairable,
    Func<int, int, int> LargestShare,
    Func<string, string, IReadOnlyList<ReturnCandidate>, int, IReadOnlyDictionary<long, string>, IReadOnlyList<long>> Returning);
