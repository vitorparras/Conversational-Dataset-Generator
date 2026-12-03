namespace Core.Persistence.Content;

/// <summary>
/// The statements of the clearance of an item: the version of the sanitizer the item is cleared for, which is the one it was written with, and the clearance is written in the
/// transaction that writes its text, after it.
/// </summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Clears the item for the version it was written with, by its values, without reading the item: the database takes it only in the transaction that wrote the text of the item, not
    /// emptied, and for the version it holds.
    /// </summary>
    internal const string InsertItemClearance = "INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (@domain, @item, @version)";

    /// <summary>The clearances of the domain declared, as the database writes them, for the copy of the data.</summary>
    internal const string ReadCopyItemCleared = "SELECT pg_catalog.to_jsonb(t)::text FROM content.item_cleared t ORDER BY id";
}
