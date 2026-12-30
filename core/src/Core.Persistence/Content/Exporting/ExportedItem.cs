using Core.Persistence.Content.Opinions;

namespace Core.Persistence.Content.Exporting;

/// <summary>An item of a campaign as the rule of what leaves is told of it: codes and digests, and never a word of it.</summary>
/// <param name="Standing">How far it is.</param>
/// <param name="Code">The code drawn for it.</param>
/// <param name="Condition">The condition its material came in under.</param>
public sealed record ExportedItem(StandingItem Standing, string Code, string Condition)
{
    /// <summary>The digest of its text as it is kept.</summary>
    public required string TextDigest { get; init; }

    /// <summary>Whether its text waits to be sanitized again.</summary>
    public bool Held { get; init; }

    /// <summary>The digest of its readings and of its resolution.</summary>
    public required string ReadingsDigest { get; init; }

    /// <summary>Why the reading the resolution chose did not decide, as a reason of the taxonomy; none when it decided or none was chosen.</summary>
    public string? ChosenReason { get; init; }

    /// <summary>The categories it ended with.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>Every category and every value of an axis any of its readings carries.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];
}
