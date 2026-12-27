namespace Core.Persistence.Content.Writing;

/// <summary>Pseudonymized items of an open batch written in one transaction, all or none, in the order they are given.</summary>
/// <param name="BatchId">The batch the items come in with, which must be open.</param>
/// <param name="Items">At least one item, each with its pseudonymized text and the entries of its map, every one of an occurrence to pseudonymize.</param>
public sealed record NewItemGroup(long BatchId, IReadOnlyList<NewItemText> Items)
{
    /// <summary>
    /// Told the index in the group of the item the writing is at, so that whoever wrote the group knows, when it fails, the item it failed at; told null when what stops it is of no item
    /// known, as the opening of the connection, the commit or another writing.
    /// </summary>
    public Action<int?> At { get; init; } = static _ => { };
}
