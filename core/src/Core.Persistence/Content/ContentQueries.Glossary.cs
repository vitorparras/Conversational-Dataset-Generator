namespace Core.Persistence.Content;

/// <summary>The statements of the entries of the glossary, whose texts are stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Records an entry, in force from the moment the database writes, in the place of the one it names, when it names one.</summary>
    internal const string InsertGlossaryEntry =
        "INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, common_meaning, distinction, dek_epoch, dek_wrapped, written_by, replaces) "
        + "VALUES (@domain, @term, @meaning, @context, @example, @common, @distinction, @epoch, @wrapped, @person, @replaces) RETURNING id";

    /// <summary>Every entry of the domain declared, the newest first, with the one it replaced, the one that replaced it and whether its example is withheld.</summary>
    internal const string ReadGlossaryEntries =
        "SELECT e.id, e.written_at, e.term, e.meaning, e.usage_context, e.example, e.common_meaning, e.distinction, e.dek_epoch, e.dek_wrapped, p.id, p.written_at, n.id, n.written_at, "
        + "EXISTS (SELECT 1 FROM content.example_withheld w WHERE w.glossary_entry_id = e.id) "
        + "FROM content.glossary_entry e LEFT JOIN content.glossary_entry p ON p.id = e.replaces LEFT JOIN content.glossary_entry n ON n.replaces = e.id ORDER BY e.id DESC";

    /// <summary>The entries of the person in force in the domain declared, in the columns of <see cref="ReadGlossaryEntries"/>, with none of the ones replaced.</summary>
    internal const string ReadGlossaryEntriesInForceOf =
        "SELECT e.id, e.written_at, e.term, e.meaning, e.usage_context, e.example, e.common_meaning, e.distinction, e.dek_epoch, e.dek_wrapped, "
        + "NULL::bigint, NULL::timestamptz, NULL::bigint, NULL::timestamptz, false FROM content.glossary_entry e WHERE e.written_by = @person "
        + "AND NOT EXISTS (SELECT 1 FROM content.glossary_entry n WHERE n.replaces = e.id)";

    /// <summary>The items of the domain declared not emptied, whose texts the example of an entry is looked for in.</summary>
    internal const string ReadItemsNotEmptied = "SELECT id FROM content.item_text WHERE emptied_at IS NULL ORDER BY id";

    /// <summary>Every entry of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyGlossaryEntry = "SELECT pg_catalog.to_jsonb(t)::text FROM content.glossary_entry t ORDER BY id";

    /// <summary>The keys of the entries wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderGlossaryKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_entry WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the entries after the one given, a batch at a time.</summary>
    internal const string ReadGlossaryKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_entry WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of an entry; only the wrapped key and its epoch change.</summary>
    internal const string RewrapGlossaryKey = "UPDATE content.glossary_entry SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";
}
