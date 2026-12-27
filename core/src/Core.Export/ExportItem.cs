namespace Core.Export;

/// <summary>One item of the campaign, as the rule of what leaves takes it: codes and digests, never a text nor where it came from.</summary>
/// <param name="Code">The code drawn for the item, the only name it has outside.</param>
/// <param name="Condition">The condition its material came in under; none takes the strictest there is.</param>
public sealed record ExportItem(string Code, string? Condition)
{
    /// <summary>The reason, in <see cref="ExportSelection.LeftOut"/>, of an item stricter than what the contract covers.</summary>
    public const string Stricter = "stricter_condition";

    /// <summary>The reason, in <see cref="ExportSelection.LeftOut"/>, of an item that lost its text.</summary>
    public const string Emptied = "emptied";

    /// <summary>The digest of the text that would leave.</summary>
    public required string TextDigest { get; init; }

    /// <summary>The digest of the readings of the item and of its resolution.</summary>
    public required string ReadingsDigest { get; init; }

    /// <summary>Why the item stays out whatever the contract, as a code; none when it may leave.</summary>
    public string? LeftOut { get; init; }

    /// <summary>Whether the item was emptied, so that nothing of it leaves; the readings of one left out for any other reason leave apart, without the text.</summary>
    public bool IsEmptied { get; init; }

    /// <summary>Every category the item ended with, and not only the principal one.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>Every category and every value of an axis any reading of the item carries.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];
}
