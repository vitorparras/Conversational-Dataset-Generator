namespace Core.Persistence.Content;

/// <summary>The statements of the entries of the glossary, whose texts are stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Records an entry, which waits for the check of its example, to take the place of the one it names, when it names one.</summary>
    internal const string InsertGlossaryEntry =
        "INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, common_meaning, distinction, dek_epoch, dek_wrapped, written_by, replaces) "
        + "VALUES (@domain, @term, @meaning, @context, @example, @common, @distinction, @epoch, @wrapped, @person, @replaces) RETURNING id";

    /// <summary>The entry given when it was checked and accepted, which it never stops being.</summary>
    internal const string ReadGlossaryEntryAccepted = "SELECT id FROM content.glossary_entry WHERE id = @replaces AND state = 'holds'";

    /// <summary>
    /// Every entry of the domain declared that the actor sees, the newest first, with the one it replaced, the one that holds in its place, whether its example is withheld, how far its check went and
    /// whether one that would replace it is being checked.
    /// </summary>
    internal const string ReadGlossaryEntries =
        "SELECT e.id, e.written_at, e.term, e.meaning, e.usage_context, e.example, e.common_meaning, e.distinction, e.dek_epoch, e.dek_wrapped, p.id, p.written_at, n.id, n.written_at, "
        + "EXISTS (SELECT 1 FROM content.example_withheld w WHERE w.glossary_entry_id = e.id), e.state, e.checked_items, e.items_to_check, e.unopened_items, "
        + "EXISTS (SELECT 1 FROM content.glossary_entry c WHERE c.replaces = e.id AND c.state = 'checking') FROM content.glossary_entry e "
        + "LEFT JOIN content.glossary_entry p ON p.id = e.replaces LEFT JOIN content.glossary_entry n ON n.replaces = e.id AND n.state = 'holds' ORDER BY e.id DESC";

    /// <summary>The entries of the person that hold in the domain declared or wait to, in the columns of <see cref="ReadGlossaryEntries"/>, with none of the ones replaced.</summary>
    internal const string ReadGlossaryEntriesInForceOf =
        "SELECT e.id, e.written_at, e.term, e.meaning, e.usage_context, e.example, e.common_meaning, e.distinction, e.dek_epoch, e.dek_wrapped, "
        + "NULL::bigint, NULL::timestamptz, NULL::bigint, NULL::timestamptz, false, e.state, 0, 0, 0, false FROM content.glossary_entry e WHERE e.written_by = @person "
        + "AND e.state <> 'refused' AND NOT EXISTS (SELECT 1 FROM content.glossary_entry n WHERE n.replaces = e.id AND n.state = 'holds')";

    /// <summary>The entry of the domain declared that waits longest for its check: the example sealed with the key of the row, who wrote it, whether they are active still, and how far the check went.</summary>
    internal const string ReadGlossaryEntryToCheck =
        "SELECT e.id, e.example, e.dek_epoch, e.dek_wrapped, e.written_by, p.active, e.checked_to, e.checked_items, e.items_to_check, e.unopened_items "
        + "FROM content.glossary_entry e JOIN public.person p ON p.id = e.written_by WHERE e.state = 'checking' ORDER BY e.id LIMIT 1";

    /// <summary>Moves on the check of an entry from where it was read; no row when another process moved it meanwhile.</summary>
    internal const string CloseGlossaryCheckStep =
        "UPDATE content.glossary_entry SET state = @state, checked_to = @to, checked_items = @checked, items_to_check = @total, unopened_items = @unopened "
        + "WHERE id = @entry AND state = 'checking' AND checked_to = @from RETURNING id";

    /// <summary>The items of the domain declared not emptied, whose texts the example of an entry is looked for in.</summary>
    internal const string ReadItemsNotEmptied = "SELECT id FROM content.item_text WHERE emptied_at IS NULL ORDER BY id";

    /// <summary>The items of the domain declared not emptied after the one given, a batch at a time, each with how many there are in all.</summary>
    internal const string ReadItemsNotEmptiedAfter = "SELECT id, count(*) OVER () FROM content.item_text WHERE emptied_at IS NULL AND id > @after ORDER BY id LIMIT @batch";

    /// <summary>Every entry of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyGlossaryEntry = "SELECT pg_catalog.to_jsonb(t)::text FROM content.glossary_entry t ORDER BY id";

    /// <summary>The keys of the entries wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderGlossaryKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_entry WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the entries after the one given, a batch at a time.</summary>
    internal const string ReadGlossaryKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_entry WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of an entry; only the wrapped key and its epoch change.</summary>
    internal const string RewrapGlossaryKey = "UPDATE content.glossary_entry SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";
}
