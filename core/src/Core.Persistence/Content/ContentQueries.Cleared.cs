namespace Core.Persistence.Content;

/// <summary>
/// The statements of the clearance of an item: an item is read only when cleared for the version of the sanitizer it was written with, and the clearance is written in the transaction that
/// writes its text, after it.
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

    /// <summary>Whether an item of the sample of the batch, from the first place to the one given, is withheld; nothing when the domain is not declared.</summary>
    internal const string ReadSampleWithheld = "SELECT public.batch_sample_withheld(@id, d, @upto) FROM public.declared_domain() AS d WHERE d IS NOT NULL";

    /// <summary>Whether the item at the place given of the sample of the batch is withheld; nothing when the domain is not declared.</summary>
    internal const string ReadSampleItemWithheld = "SELECT public.batch_sample_item_withheld(@id, d, @upto) FROM public.declared_domain() AS d WHERE d IS NOT NULL";
}
