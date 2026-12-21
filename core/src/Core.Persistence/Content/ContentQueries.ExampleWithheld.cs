namespace Core.Persistence.Content;

/// <summary>The statements of the examples found in material that came in after they were written: which entry or category each is of, never the example nor the item.</summary>
public static partial class ContentQueries
{
    /// <summary>The entries of the domain declared whose example is still shown, replaced ones too, with the example sealed and the key of the row.</summary>
    internal const string ReadExamplesNotWithheld =
        "SELECT e.id, e.example, e.dek_epoch, e.dek_wrapped FROM content.glossary_entry e "
        + "WHERE NOT EXISTS (SELECT 1 FROM content.example_withheld w WHERE w.glossary_entry_id = e.id) ORDER BY e.id";

    /// <summary>Withholds the example of the entry or of the category given; no row when it is withheld already.</summary>
    internal const string InsertExampleWithheld =
        "INSERT INTO content.example_withheld (domain_id, glossary_entry_id, taxonomy_version, category) VALUES (@domain, @entry, @version, @category) ON CONFLICT DO NOTHING RETURNING id";

    /// <summary>The categories of the version given whose examples no screen shows any more.</summary>
    internal const string ReadCategoriesWithheld = "SELECT category FROM content.example_withheld WHERE taxonomy_version = @version ORDER BY category";

    /// <summary>Every example withheld in the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExampleWithheld = "SELECT pg_catalog.to_jsonb(t)::text FROM content.example_withheld t ORDER BY id";
}
