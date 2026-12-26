namespace Core.Persistence.Content;

/// <summary>The statements of the examples found in material that came in after they were written: which entry or category each is of, never the example nor the item.</summary>
public static partial class ContentQueries
{
    /// <summary>The entries of the domain declared whose example is still shown, replaced ones and ones being checked too, with the example sealed and the key of the row.</summary>
    internal const string ReadExamplesNotWithheld =
        "SELECT e.id, e.example, e.dek_epoch, e.dek_wrapped FROM content.glossary_entry e "
        + "WHERE e.state <> 'refused' AND NOT EXISTS (SELECT 1 FROM content.example_withheld w WHERE w.glossary_entry_id = e.id) ORDER BY e.id";

    /// <summary>The row that withholds the example of the entry given; none while it is shown.</summary>
    internal const string ReadWithheldOfEntry = "SELECT id FROM content.example_withheld WHERE glossary_entry_id = @entry";

    /// <summary>Withholds the example of the entry or of the category given; no row when it is withheld already.</summary>
    internal const string InsertExampleWithheld =
        "INSERT INTO content.example_withheld (domain_id, glossary_entry_id, taxonomy_version, category) VALUES (@domain, @entry, @version, @category) ON CONFLICT DO NOTHING RETURNING id";

    /// <summary>The categories of the version given whose examples no screen shows any more.</summary>
    internal const string ReadCategoriesWithheld = "SELECT category FROM content.example_withheld WHERE taxonomy_version = @version ORDER BY category";

    /// <summary>
    /// The version given when it comes back into use: another one was recorded, or came back, since it was recorded or last came back. With it the last item of the domain, and whether that item came in
    /// after the last one its examples were looked for in. No row for a version not recorded nor for the one in use already, whose examples are looked for in each material as it comes in.
    /// </summary>
    internal const string ReadVersionBackInUse =
        "SELECT v.id, coalesce(m.last, 0), coalesce(m.last, 0) > coalesce(c.last, 0) FROM content.taxonomy_version v CROSS JOIN (SELECT max(id) AS last FROM content.item_text) m "
        + "CROSS JOIN LATERAL (SELECT max(split_part(e.reference, '/', 4)::bigint) AS last, max(e.occurred_at) AS at FROM public.custody_event e WHERE e.item_kind = 'domain' "
        + "AND e.item_id = v.domain_id AND e.step = 'taxonomy_examples_checked' AND split_part(e.reference, '/', 2) = v.id::text) c WHERE v.domain_id = @domain AND v.version = @version "
        + "AND (EXISTS (SELECT 1 FROM content.taxonomy_version n WHERE n.domain_id = v.domain_id AND n.id <> v.id AND n.loaded_at > greatest(v.loaded_at, c.at)) "
        + "OR EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'domain' AND e.item_id = v.domain_id AND e.step = 'taxonomy_examples_checked' "
        + "AND split_part(e.reference, '/', 2) <> v.id::text AND e.occurred_at > greatest(v.loaded_at, c.at)))";

    /// <summary>Every example withheld in the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExampleWithheld = "SELECT pg_catalog.to_jsonb(t)::text FROM content.example_withheld t ORDER BY id";
}
