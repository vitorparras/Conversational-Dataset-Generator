using Core.Persistence.Custody;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// What the opening of a block of items answers, all or nothing: read, with one answer for each item, or refused as a whole with no text, the refusal saying why as the reading of one
/// item would.
/// </summary>
public sealed record BlockRead
{
    /// <summary><see cref="ContentReadOutcome.Read" /> when every reading was recorded; otherwise why none was.</summary>
    public required ContentReadOutcome Outcome { get; init; }

    /// <summary>One answer for each item asked, in the order asked: its text when read, or why it held none to read; empty when the block was refused.</summary>
    public IReadOnlyList<ContentReadResult> Items { get; init; } = [];

    /// <summary>The reference of the term of the grant the person read under; null for a grant that declared none.</summary>
    public string? Term { get; init; }

    /// <summary>The refusal of the chain, when it recorded none of the readings.</summary>
    public CustodyResult? Refusal { get; init; }

    /// <summary>The label of the key whose loss was declared, or that the installation does not hold, when that refused the block.</summary>
    public string? Label { get; init; }
}
