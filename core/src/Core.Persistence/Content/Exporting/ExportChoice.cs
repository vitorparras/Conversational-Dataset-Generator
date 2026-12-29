namespace Core.Persistence.Content.Exporting;

/// <summary>The items of a campaign that leave, by code.</summary>
/// <param name="Items">The ones that leave whole.</param>
/// <param name="Undecidable">The ones of which only the readings leave: their text is never opened.</param>
public sealed record ExportChoice(IReadOnlyCollection<string> Items, IReadOnlyCollection<string> Undecidable)
{
    /// <summary>Whether every text stays closed, for who needs only the places of the files: each item comes with an empty one, and only the maps below enter the chain.</summary>
    public bool KeepsTextsClosed { get; init; }

    /// <summary>Which items, by code, have the maps of their names opened while the texts stay closed; none, unless told.</summary>
    public Func<string, bool> OpensNamesOf { get; init; } = _ => false;
}
