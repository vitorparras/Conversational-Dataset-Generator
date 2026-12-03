using System.Collections.Frozen;
using System.Reflection;
using Core.Persistence.Ingestion;

namespace Core.Persistence.Content;

/// <summary>
/// Every query the system exposes over content, by name, so that a test can run each one with no domain declared and demand that it returns
/// nothing. A query is a <c>public</c> or <c>internal const string</c> field of this class, and the list is read from the fields, so adding one is all it takes
/// to be tested; the architecture rule keeps every statement over content in such a constant of this file.
/// </summary>
public static partial class ContentQueries
{
    /// <summary>The sealed raw text of an item, whether the item was emptied, and the key of the item wrapped with its epoch.</summary>
    internal const string ReadRawText = "SELECT raw_text, emptied_at IS NOT NULL, dek_epoch, dek_wrapped, accommodated_into, losses FROM content.item_text WHERE id = @id";

    /// <summary>The sealed sanitized text of an item, whether the item was emptied, and the key of the item wrapped with its epoch.</summary>
    internal const string ReadSanitizedText = "SELECT sanitized_text, emptied_at IS NOT NULL, dek_epoch, dek_wrapped, accommodated_into, losses, "
        + "NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version) FROM content.item_text i WHERE id = @id";

    /// <summary>The sealed occurrences of an item, whether the item was emptied, and the key of the item wrapped with its epoch.</summary>
    internal const string ReadOccurrences = "SELECT occurrences, emptied_at IS NOT NULL, dek_epoch, dek_wrapped FROM content.item_text WHERE id = @id";

    /// <summary>The sealed map of a reversal, whether it was emptied, and the key of the map wrapped with its epoch.</summary>
    internal const string ReadReversalEntries = "SELECT entries, emptied_at IS NOT NULL, dek_epoch, dek_wrapped FROM content.reversal_map WHERE id = @id";

    internal const string ReadFirstRawText = "SELECT id, raw_text, dek_epoch, dek_wrapped, accommodated_into, losses FROM content.item_text WHERE emptied_at IS NULL AND id > @id ORDER BY id LIMIT 1";

    internal const string ReadFirstEntries = "SELECT id, entries, dek_epoch, dek_wrapped FROM content.reversal_map WHERE emptied_at IS NULL AND id > @id ORDER BY id LIMIT 1";

    /// <summary>The rows of the copy of the data, as the database writes them, for the domain declared: the sealed columns go as the bytes they are, never opened.</summary>
    internal const string ReadCopyReplicationOccurrence = "SELECT pg_catalog.to_jsonb(t)::text FROM content.replication_occurrence t ORDER BY id";

    internal const string ReadCopyReplicationMark = "SELECT pg_catalog.to_jsonb(t)::text FROM content.replication_mark t ORDER BY id";

    internal const string ReadCopyItemText = "SELECT pg_catalog.to_jsonb(t)::text FROM content.item_text t ORDER BY id";

    internal const string ReadCopyReversalMap = "SELECT pg_catalog.to_jsonb(t)::text FROM content.reversal_map t ORDER BY id";

    internal const string ReadCopyItemEmptied = "SELECT pg_catalog.to_jsonb(t)::text FROM content.item_emptied t ORDER BY id";

    /// <summary>Writes the occurrences of a batch of the domain declared, in the order given; the identifier and the transaction are the database's.</summary>
    internal const string InsertReplicationOccurrences =
        "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + "SELECT @domain, @batch, t.i, t.p, t.tx, t.sn, t.ln, t.sd FROM unnest(@items::bigint[], @positions::integer[], @texts::text[], @senders::text[], @lengths::integer[], @saids::timestamptz[]) "
        + "WITH ORDINALITY AS t(i, p, tx, sn, ln, sd, n) ORDER BY t.n";

    /// <summary>Writes the marks a batch brings; a message already marked keeps the mark it has, since a mark is never undone.</summary>
    internal const string InsertReplicationMarks =
        "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + "SELECT @domain, @batch, t.i, t.p, t.fi, t.fp FROM unnest(@items::bigint[], @positions::integer[], @first_items::bigint[], @first_positions::integer[]) "
        + "WITH ORDINALITY AS t(i, p, fi, fp, n) ORDER BY t.n ON CONFLICT (item_id, message_position) DO NOTHING";

    /// <summary>The occurrences whose text is one of the digests given: the reading follows the batch that arrives and not the size of the domain.</summary>
    internal const string ReadReplicationOccurrences =
        "SELECT item_id, message_position, text_digest, sender_digest, text_length, said_at FROM content.replication_occurrence WHERE text_digest = ANY(@digests) ORDER BY id";

    /// <summary>The marks on the occurrences whose text is one of the digests given.</summary>
    internal const string ReadReplicationMarks =
        "SELECT m.item_id, m.message_position, m.first_item_id, m.first_message_position FROM content.replication_mark m "
        + "JOIN content.replication_occurrence o ON o.item_id = m.item_id AND o.message_position = m.message_position WHERE o.text_digest = ANY(@digests) ORDER BY m.id";

    /// <summary>Adds an item; the texts that are sealed arrive sealed, with the key of the item wrapped.</summary>
    internal const string InsertItemText =
        "WITH version AS (INSERT INTO content.sanitization_version (domain_id, version, steps) SELECT @domain::integer, @version::text, @steps::text WHERE @version::text IS NOT NULL "
        + "ON CONFLICT (version, domain_id) DO NOTHING) "
        + "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, occurrences, dek_epoch, dek_wrapped, accommodated_into, losses, "
        + "removed_passages, pseudonymized_passages, preserved_passages, sanitization_version, sanitization_trail, sanitization_counts, sanitization_untreated) "
        + "VALUES (@domain, @batch, @raw, @sanitized, @pseudonymized, @occurrences, @epoch, @wrapped, @accommodated, @losses, @removed_count, @pseudonymized_count, @preserved_count, "
        + "@version, @trail, @counts, @untreated) RETURNING id";

    /// <summary>Adds the map that reverses the pseudonyms of an item.</summary>
    internal const string InsertReversalMap =
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) VALUES (@domain, @batch, @item, @entries, @epoch, @wrapped) RETURNING id";

    /// <summary>Opens a batch of ingestion for the domain declared, under its condition of origin: it holds no content, and the state, the moments and the identifier are the database's.</summary>
    internal const string InsertIngestionBatch =
        "INSERT INTO content.ingestion_batch (domain_id, opened_by, condition, submission, received_bytes, received_digest, warning, origin_state, declared_form, source_form) "
        + "VALUES (@domain, @author, @condition, @submission, @bytes, @digest, @warning, @origin, @form, @source) RETURNING id";

    /// <summary>Keeps the origin of a batch sealed, with the key of the row wrapped, in the transaction that opens the batch.</summary>
    internal const string InsertBatchOrigin =
        "INSERT INTO content.batch_origin (domain_id, batch_id, origin, dek_epoch, dek_wrapped) VALUES (@domain, @batch, @origin, @epoch, @wrapped) RETURNING id";

    /// <summary>The sealed origin of a batch, never emptied, and the key of the row wrapped with its epoch.</summary>
    internal const string ReadBatchOrigin = "SELECT origin, false, dek_epoch, dek_wrapped FROM content.batch_origin WHERE batch_id = @id";

    /// <summary>The origins of the domain declared, as the database writes them, for the copy of the data.</summary>
    internal const string ReadCopyBatchOrigin = "SELECT pg_catalog.to_jsonb(t)::text FROM content.batch_origin t ORDER BY id";
    internal const string ReadCopySanitizationVersion = "SELECT pg_catalog.to_jsonb(t)::text FROM content.sanitization_version t ORDER BY id";

    /// <summary>The keys, wrapped, that an epoch older than the newest wraps, among the origins; a page of them.</summary>
    internal const string ReadOlderOriginKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.batch_origin WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    internal const string ReadOriginKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.batch_origin WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of an origin; only the wrapped key and its epoch change.</summary>
    internal const string RewrapOriginKey = "UPDATE content.batch_origin SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";

    /// <summary>The state, the motive and the condition of a batch of the domain, whatever its state: a batch rejected stays consultable after its material is gone.</summary>
    internal const string ReadIngestionBatch = "SELECT state, motive, opened_by, condition FROM content.ingestion_batch WHERE id = @id";

    /// <summary>The condition of an item that can be read, from the view that joins the item to its batch.</summary>
    internal const string ReadItemCondition = "SELECT condition FROM public.item_condition WHERE item_id = @id";

    /// <summary>The batches of the domain declared, as the database writes them, for the copy of the data.</summary>
    internal const string ReadCopyIngestionBatch = "SELECT pg_catalog.to_jsonb(t)::text FROM content.ingestion_batch t ORDER BY id";

    /// <summary>The batches of the domain declared, newest first, by state and by the moment of the submission, with what each submission brought.</summary>
    internal const string ReadIngestionBatchPage =
        "SELECT b.id, b.state, b.motive, b.opened_by, b.opened_at, b.submission, b.received_bytes, b.received_digest, b.warning, b.origin_state, b.declared_form, b.source_form, "
        + "(SELECT min(p.id) FROM content.ingestion_batch p WHERE b.motive = '" + BatchMotives.AlreadyReceivedMotive + "' AND p.state = 'accepted' AND p.received_digest = b.received_digest) "
        + "FROM content.ingestion_batch b "
        + "WHERE (@state::text IS NULL OR b.state = @state) AND (@from::timestamptz IS NULL OR b.opened_at >= @from) AND (@until::timestamptz IS NULL OR b.opened_at < @until) "
        + "ORDER BY b.opened_at DESC, b.id DESC LIMIT @limit";

    /// <summary>One batch of the domain declared, as the register shows it.</summary>
    internal const string ReadIngestionBatchEntry =
        "SELECT b.id, b.state, b.motive, b.opened_by, b.opened_at, b.submission, b.received_bytes, b.received_digest, b.warning, b.origin_state, b.declared_form, b.source_form, "
        + "(SELECT min(p.id) FROM content.ingestion_batch p WHERE b.motive = '" + BatchMotives.AlreadyReceivedMotive + "' AND p.state = 'accepted' AND p.received_digest = b.received_digest) "
        + "FROM content.ingestion_batch b WHERE b.id = @id";

    /// <summary>The first batch of the domain declared that accepted a file with the digest, which makes the next one with it a repeat.</summary>
    internal const string ReadPreviousBatch = "SELECT id FROM content.ingestion_batch WHERE state = 'accepted' AND received_digest = @digest ORDER BY id LIMIT 1";

    /// <summary>Where an item came from: the batch that kept it and what the submission of that batch brought.</summary>
    internal const string ReadItemProvenance =
        "SELECT b.id, b.opened_at, b.opened_by, b.submission FROM content.item_text i JOIN content.ingestion_batch b ON b.id = i.batch_id WHERE i.id = @id";

    /// <summary>Closes a batch that is open, accepted or rejected with its motive; the database refuses it without the event of the closing in the same transaction.</summary>
    internal const string CloseIngestionBatch = "UPDATE content.ingestion_batch SET state = @state, motive = @motive WHERE id = @id AND state = 'open'";

    /// <summary>Removes the marks of a batch just rejected, first of all; the database refuses it for any batch that is not rejected in this transaction.</summary>
    internal const string RemoveBatchMarks = "DELETE FROM content.replication_mark WHERE batch_id = @id";

    /// <summary>Removes the occurrences of a batch just rejected, after its marks and before its maps; the database refuses it for any batch that is not rejected in this transaction.</summary>
    internal const string RemoveBatchOccurrences = "DELETE FROM content.replication_occurrence WHERE batch_id = @id";

    /// <summary>Removes the maps of a batch just rejected, before its items; the database refuses it for any batch that is not rejected in this transaction.</summary>
    internal const string RemoveBatchMaps = "DELETE FROM content.reversal_map WHERE batch_id = @id";

    /// <summary>Removes the items of a batch just rejected, after its maps; the database refuses it for any batch that is not rejected in this transaction.</summary>
    internal const string RemoveBatchItems = "DELETE FROM content.item_text WHERE batch_id = @id";

    /// <summary>The row of an item of the domain that was emptied, none when it was not; asked of the table of the items emptied, so that the audit sees no read of a text.</summary>
    internal const string ReadItemEmptied = "SELECT true FROM content.item_emptied WHERE item_id = @id";

    /// <summary>
    /// When, by whom, why and for which protocol an item of the domain was emptied, none when it was not:
    /// the table of the items emptied joined to the event of the chain, with no text read.
    /// </summary>
    internal const string ReadEmptiedItem =
        "SELECT e.occurred_at, p.name, e.reason, e.reference FROM content.item_emptied i "
        + "JOIN public.custody_event e ON e.item_id = i.item_id AND e.item_kind = 'item_text' AND e.step = 'item_emptied' "
        + "JOIN public.person p ON p.id = e.actor_person_id WHERE i.item_id = @id ORDER BY e.sequence LIMIT 1";

    /// <summary>
    /// Empties an item: the marker is set and every column of content is cleared, the key of the item with them, in one statement; an item emptied already is left as it is.
    /// </summary>
    internal const string EmptyItemText =
        "UPDATE content.item_text SET emptied_at = now(), raw_text = NULL, sanitized_text = NULL, pseudonymized_text = NULL, occurrences = NULL, "
        + "removed_passages = 0, pseudonymized_passages = 0, preserved_passages = 0, sanitization_version = NULL, sanitization_trail = NULL, sanitization_counts = NULL, "
        + "sanitization_untreated = NULL, dek_epoch = NULL, dek_wrapped = NULL "
        + "WHERE id = @id AND emptied_at IS NULL RETURNING id";

    /// <summary>Empties the maps of an item, with the item: the marker is set and the entries and the key of the map are cleared.</summary>
    internal const string EmptyReversalMaps = "UPDATE content.reversal_map SET emptied_at = now(), entries = NULL, dek_epoch = NULL, dek_wrapped = NULL WHERE item_id = @id AND emptied_at IS NULL";

    /// <summary>The keys, wrapped, that an epoch older than the newest wraps, among the items not emptied; a page of them.</summary>
    internal const string ReadOlderItemKeys =
        "SELECT id, dek_epoch, dek_wrapped FROM content.item_text WHERE emptied_at IS NULL AND dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys, wrapped, that an epoch older than the newest wraps, among the maps not emptied; a page of them.</summary>
    internal const string ReadOlderMapKeys =
        "SELECT id, dek_epoch, dek_wrapped FROM content.reversal_map WHERE emptied_at IS NULL AND dek_epoch < @newest ORDER BY id LIMIT 500";

    internal const string ReadItemKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.item_text WHERE emptied_at IS NULL AND id > @after ORDER BY id LIMIT @batch";

    internal const string ReadMapKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.reversal_map WHERE emptied_at IS NULL AND id > @after ORDER BY id LIMIT @batch";

    /// <summary>The sealed raw texts of three items not emptied, each with the key of the item wrapped with its epoch: the sample that the rehearsal of the recovery opens.</summary>
    internal const string ReadRawSamples = "SELECT raw_text, dek_epoch, dek_wrapped FROM content.item_text WHERE emptied_at IS NULL ORDER BY id LIMIT 3";

    /// <summary>The sealed maps of three reversals not emptied, each with the key of the map wrapped with its epoch: the sample that the rehearsal of the recovery opens.</summary>
    internal const string ReadMapSamples = "SELECT entries, dek_epoch, dek_wrapped FROM content.reversal_map WHERE emptied_at IS NULL ORDER BY id LIMIT 3";

    /// <summary>Wraps again the key of an item not emptied; only the wrapped key and its epoch change.</summary>
    internal const string RewrapItemKey = "UPDATE content.item_text SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id AND emptied_at IS NULL";

    /// <summary>Wraps again the key of a map not emptied; only the wrapped key and its epoch change.</summary>
    internal const string RewrapMapKey = "UPDATE content.reversal_map SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id AND emptied_at IS NULL";

    /// <summary>The epochs that the keys of the rows not emptied name, in the domain declared.</summary>
    internal const string ReadEpochsInUse =
        "SELECT dek_epoch FROM content.item_text WHERE emptied_at IS NULL UNION SELECT dek_epoch FROM content.reversal_map WHERE emptied_at IS NULL "
        + "UNION SELECT dek_epoch FROM content.batch_origin UNION SELECT dek_epoch FROM content.date_shift UNION SELECT dek_epoch FROM content.reversal_request";

    /// <summary>The state, the sample and the review of the batch of the domain declared, whatever its state.</summary>
    internal const string ReadBatchReview =
        "SELECT state, review_sample, sampled_at, reviewed_by, reviewed_at, review_finding, reviewed_position, finding_position FROM content.ingestion_batch WHERE id = @id";

    /// <summary>Writes the sample of an open batch that has none.</summary>
    internal const string CloseBatchSample = "UPDATE content.ingestion_batch SET review_sample = @sample WHERE id = @id AND state = 'open' AND review_sample IS NULL";

    /// <summary>Records a review that found nothing, for an open batch whose sample was drawn and not reviewed.</summary>
    internal const string CloseBatchReviewClean =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL";

    /// <summary>Records a review that found something and rejects the batch with it, in the one statement.</summary>
    internal const string CloseBatchReviewFound =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive "
        + "WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND @place BETWEEN 1 AND least(reviewed_position + 1, cardinality(string_to_array(review_sample, ',')))";

    /// <summary>
    /// Marks the next place of the sample as reviewed, only if the place before it is the last one marked, so that the second of two who mark the same place writes nothing, and only if the
    /// items up to it have the pseudonymized text and none of them is withheld.
    /// </summary>
    internal const string CloseBatchPlace =
        "UPDATE content.ingestion_batch SET reviewed_position = @position WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND reviewed_position = @position - 1 AND @position <= cardinality(string_to_array(review_sample, ',')) AND public.batch_sample_pseudonymized(id, domain_id, @position) "
        + "AND NOT public.batch_sample_withheld(id, domain_id, @position)";

    /// <summary>Which reading the item of the sample takes, the pseudonymized text or none when the item has not it; null when the item is not one the review may read.</summary>
    internal const string ReadSampleStep = "SELECT step FROM public.batch_sample_step(@batch, @domain, @item) AS step WHERE step IS NOT NULL";

    /// <summary>The sealed text of the item of the sample and the key that opens it, only after the event of its reading was written by the same transaction.</summary>
    internal const string ReadSampleText = "SELECT read_step, sealed_text, key_epoch, key_wrapped FROM public.batch_sample_text(@batch, @domain, @item)";

    /// <summary>Whether every item of the sample of the batch, from the first place to the one given, has the pseudonymized text; nothing when the domain is not declared.</summary>
    internal const string ReadSamplePseudonymized = "SELECT public.batch_sample_pseudonymized(@id, d, @upto) FROM public.declared_domain() AS d WHERE d IS NOT NULL";

    /// <summary>The queries over content, as the statement each one runs, by the name of its constant.</summary>
    public static IReadOnlyDictionary<string, string> All { get; } = Declared(typeof(ContentQueries));

    /// <summary>The public and internal string constants the type declares, by name; a public constant is refused by the analyzer, so the queries are internal.</summary>
    internal static FrozenDictionary<string, string> Declared(Type type) =>
        type.GetRuntimeFields()
            .Where(field => Exposed(field, type))
            .Where(IsQuery)
            .ToFrozenDictionary(field => field.Name, field => (string)field.GetRawConstantValue()!, StringComparer.Ordinal);

    /// <summary>Whether the field is declared by the type itself and is not private.</summary>
    private static bool Exposed(FieldInfo field, Type type) => field.DeclaringType == type && !field.IsPrivate;

    /// <summary>Whether the field is a string constant.</summary>
    private static bool IsQuery(FieldInfo field) => field.IsLiteral && field.FieldType == typeof(string);
}
