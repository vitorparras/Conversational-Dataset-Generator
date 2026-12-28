namespace Core.Persistence.Content.Exporting;

/// <summary>The items of a campaign that leave, by code.</summary>
/// <param name="Items">The ones that leave whole.</param>
/// <param name="Undecidable">The ones of which only the readings leave: their text is never opened.</param>
public sealed record ExportChoice(IReadOnlyCollection<string> Items, IReadOnlyCollection<string> Undecidable)
{
    /// <summary>Whether every text stays closed, for who needs only the places of the files: each item comes with an empty one, and nothing enters the chain.</summary>
    public bool KeepsTextsClosed { get; init; }
}
