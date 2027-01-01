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

    /// <summary>The sealed pseudonymized text of an item, whether the item was emptied, the key of the item wrapped with its epoch, and whether it is withheld, as the sanitized text.</summary>
    internal const string ReadPseudonymizedText = "SELECT pseudonymized_text, emptied_at IS NOT NULL, dek_epoch, dek_wrapped, accommodated_into, losses, "
        + "NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version) FROM content.item_text i WHERE id = @id";

    /// <summary>
    /// The parts of the material of the item given, in its accepted batch: each item with its form, its structure and whether it was emptied, by position and then by entrance, read
    /// from the list of the items and never from the table of the texts; nothing when the item is not of an accepted batch of the domain declared.
    /// </summary>
    internal const string ReadMaterialOutline =
        "SELECT l.item_id, l.batch_id, COALESCE(l.accommodated_into, b.declared_form), l.position, l.replies_to, l.said_at, l.author_marker, "
        + "EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) "
        + "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.domain_id = l.domain_id "
        + "WHERE b.state = 'accepted' AND l.batch_id = (SELECT t.batch_id FROM content.item_listing t WHERE t.item_id = @item) ORDER BY l.position, l.item_id";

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

    internal const string ReadCopyItemListing = "SELECT pg_catalog.to_jsonb(t)::text FROM content.item_listing t ORDER BY id";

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
        + "removed_passages, pseudonymized_passages, preserved_passages, sanitization_version, sanitization_trail, sanitization_counts, sanitization_untreated, model_version, contract_version, "
        + "position, replies_to, said_at, author_marker) "
        + "VALUES (@domain, @batch, @raw, @sanitized, @pseudonymized, @occurrences, @epoch, @wrapped, @accommodated, @losses, @removed_count, @pseudonymized_count, @preserved_count, "
        + "@version, @trail, @counts, @untreated, @model, @contract, @position, @replies_to, @said_at, @author_marker) RETURNING id";

    /// <summary>Adds the map that reverses the pseudonyms of an item.</summary>
    internal const string InsertReversalMap =
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) VALUES (@domain, @batch, @item, @entries, @epoch, @wrapped) RETURNING id";

    /// <summary>Opens a batch of ingestion for the domain declared, under its condition of origin: it holds no content, and the state, the moments and the identifier are the database's.</summary>
    internal const string InsertIngestionBatch =
        "INSERT INTO content.ingestion_batch (domain_id, opened_by, condition, submission, received_bytes, received_digest, warning, origin_state, declared_form, source_form, "
        + "declared_digest_algorithm, declared_digest) "
        + "VALUES (@domain, @author, @condition, @submission, @bytes, @digest, @warning, @origin, @form, @source, @algorithm, @declared) RETURNING id";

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

    /// <summary>Whether the batch b is open and the chain does not say that its submission ended; for the reading of one batch, since it asks the chain for each row.</summary>
    private const string UnfinishedBatch =
        "(b.state = 'open' AND b.submission IS NOT NULL AND NOT EXISTS (SELECT 1 FROM public.custody_event e "
        + "WHERE e.item_kind = 'ingestion_batch' AND e.item_id = b.id AND e.step = 'batch_sanitized'))";

    /// <summary>
    /// The batches of the domain declared, newest first, by state and by the moment of the submission, with what each submission brought. The page is cut first, and the chain is asked once,
    /// by its index of item and step, which of the open batches of the page have a submission that ended.
    /// </summary>
    internal const string ReadIngestionBatchPage =
        "WITH page AS (SELECT * FROM content.ingestion_batch b "
        + "WHERE (@state::text IS NULL OR b.state = @state) AND (@from::timestamptz IS NULL OR b.opened_at >= @from) AND (@until::timestamptz IS NULL OR b.opened_at < @until) "
        + "ORDER BY b.opened_at DESC, b.id DESC LIMIT @limit), "
        + "ended AS MATERIALIZED (SELECT DISTINCT e.item_id FROM public.custody_event e WHERE e.item_kind = 'ingestion_batch' AND e.step = 'batch_sanitized' "
        + "AND e.item_id = ANY (ARRAY(SELECT id FROM page WHERE state = 'open' AND submission IS NOT NULL))) "
        + "SELECT b.id, b.state, b.motive, b.opened_by, b.opened_at, b.submission, b.received_bytes, b.received_digest, b.warning, b.origin_state, b.declared_form, b.source_form, "
        + "(SELECT min(p.id) FROM content.ingestion_batch p WHERE b.motive = '" + BatchMotives.AlreadyReceivedMotive + "' AND p.state = 'accepted' AND p.received_digest = b.received_digest), "
        + "b.declared_digest_algorithm, b.declared_digest, (b.state = 'open' AND b.submission IS NOT NULL AND ended.item_id IS NULL) "
        + "FROM page b LEFT JOIN ended ON ended.item_id = b.id ORDER BY b.opened_at DESC, b.id DESC";

    /// <summary>One batch of the domain declared, as the register shows it.</summary>
    internal const string ReadIngestionBatchEntry =
        "SELECT b.id, b.state, b.motive, b.opened_by, b.opened_at, b.submission, b.received_bytes, b.received_digest, b.warning, b.origin_state, b.declared_form, b.source_form, "
        + "(SELECT min(p.id) FROM content.ingestion_batch p WHERE b.motive = '" + BatchMotives.AlreadyReceivedMotive + "' AND p.state = 'accepted' AND p.received_digest = b.received_digest), "
        + "b.declared_digest_algorithm, b.declared_digest, " + UnfinishedBatch
        + " FROM content.ingestion_batch b WHERE b.id = @id";

    /// <summary>The first batch of the domain declared that accepted a file with the digest, which makes the next one with it a repeat.</summary>
    internal const string ReadPreviousBatch = "SELECT id FROM content.ingestion_batch WHERE state = 'accepted' AND received_digest = @digest ORDER BY id LIMIT 1";

    /// <summary>Where an item came from: the batch that kept it and what the submission of that batch brought, read from the listing, so that no text is read.</summary>
    internal const string ReadItemProvenance =
        "SELECT b.id, b.opened_at, b.opened_by, b.submission FROM content.item_listing i JOIN content.ingestion_batch b ON b.id = i.batch_id WHERE i.item_id = @id";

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
    /// How many times the person opened the pseudonymized texts of the items given since they last recorded the target, as the chain recorded it, so that an item that comes back counts as one never
    /// read; no row when none, as every reading query, and the items of another domain are not counted.
    /// </summary>
    internal const string ReadMaterialReadings =
        "SELECT count(*) FROM public.custody_event e WHERE e.item_kind = 'item_text' AND e.item_id = ANY(@ids) AND e.step = 'pseudonymized_text_read' AND e.actor_person_id = @person "
        + "AND EXISTS (SELECT 1 FROM content.item_listing l WHERE l.item_id = e.item_id) "
        + "AND e.occurred_at > COALESCE((SELECT pg_catalog.max(n.recorded_at) FROM content.annotation n WHERE n.author_id = @person AND n.item_id = @target AND n.target_kind = 'item'), '-infinity') "
        + "HAVING count(*) > 0";

    /// <summary>How many readings of the pseudonymized text of the item the person made, counted in the chain by the index of the item and the step; no row when none, as every reading query, nor when the item is of another domain.</summary>
    internal const string ReadItemReadings =
        "SELECT count(*) FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @id AND step = 'pseudonymized_text_read' AND actor_person_id = @person "
        + "AND EXISTS (SELECT 1 FROM content.item_listing l WHERE l.item_id = @id) HAVING count(*) > 0";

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
        + "UNION SELECT dek_epoch FROM content.batch_origin UNION SELECT dek_epoch FROM content.date_shift UNION SELECT dek_epoch FROM content.reversal_request "
        + "UNION SELECT dek_epoch FROM content.criterion_decision UNION SELECT dek_epoch FROM content.glossary_entry "
        + "UNION SELECT dek_epoch FROM content.glossary_doubt WHERE dek_epoch IS NOT NULL UNION SELECT dek_epoch FROM content.export_request";

    /// <summary>The state, the sample and the review of the batch of the domain declared, whatever its state.</summary>
    internal const string ReadBatchReview =
        "SELECT state, review_sample, sampled_at, reviewed_by, reviewed_at, review_finding, reviewed_position, finding_position, " + UnfinishedBatch + " FROM content.ingestion_batch b WHERE id = @id";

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
    public static IReadOnlyDictionary<string, string> All => Declared(typeof(ContentQueries));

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

    // The statements of the clearance of an item: an item is read only when cleared for the version of the sanitizer it was written with, and the clearance is written in the transaction that
    // writes its text, after it.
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

    // The statements of the shift of the dates (decision 0020): the one row of the domain declared, sealed, and the key that wraps it.
    /// <summary>The sealed shift of the domain named, beside the row policy, and the key of its row wrapped with its epoch; the domain holds one row at most.</summary>
    internal const string ReadDateShift = "SELECT shift, dek_epoch, dek_wrapped FROM content.date_shift WHERE domain_id = @domain";

    /// <summary>Keeps the shift drawn for the domain declared unless the domain already holds one, which a second draw loses to.</summary>
    internal const string InsertDateShift =
        "INSERT INTO content.date_shift (domain_id, shift, dek_epoch, dek_wrapped) VALUES (@domain, @shift, @epoch, @wrapped) ON CONFLICT (domain_id) DO NOTHING";

    /// <summary>The keys, wrapped, that an epoch older than the newest wraps, among the shifts; a page of them.</summary>
    internal const string ReadOlderShiftKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.date_shift WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    internal const string ReadShiftKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.date_shift WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>The shift of the domain declared, as the database writes it, for the copy of the data: the sealed columns go as the bytes they are, never opened.</summary>
    internal const string ReadCopyDateShift = "SELECT pg_catalog.to_jsonb(t)::text FROM content.date_shift t ORDER BY id";

    /// <summary>Wraps again the key of a shift; only the wrapped key and its epoch change.</summary>
    internal const string RewrapShiftKey = "UPDATE content.date_shift SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";

    // The queries of the markers an item holds and of the ones held in the installation (issue 101).
    /// <summary>The markers held and the markers of each item of the domain declared, as the database writes them, for the copy of the data.</summary>
    internal const string ReadCopyMarkerInUse = "SELECT pg_catalog.to_jsonb(t)::text FROM content.marker_in_use t ORDER BY id";

    internal const string ReadCopyItemMarker = "SELECT pg_catalog.to_jsonb(t)::text FROM content.item_marker t ORDER BY id";

    /// <summary>
    /// Holds the markers of an item in the installation for its batch, the kind read from the word of the marker, and returns the ones the batch holds: the ones won now and the ones an
    /// earlier message of the same conversation won (0057). A marker another batch holds, of this domain or of another, is passed over and not returned, so whoever drew it learns it lost
    /// the draw without reading the row that won it; so is one another item holds in a batch that is no conversation, where each item counts as a conversation of its own.
    /// </summary>
    internal const string InsertMarkersInUse =
        "WITH won AS (INSERT INTO content.marker_in_use (domain_id, batch_id, marker, kind) SELECT @domain, @batch, m, CASE split_part(m, '_', 1) WHEN 'PESSOA' THEN 'person' "
        + "WHEN 'LUGAR' THEN 'place' WHEN 'ORGANIZACAO' THEN 'organization' END FROM unnest(@markers::text[]) AS t(m) ON CONFLICT DO NOTHING RETURNING marker) "
        + "SELECT marker FROM won UNION SELECT u.marker FROM content.marker_in_use u WHERE u.batch_id = @batch AND u.marker = ANY(@markers::text[]) "
        + "AND (EXISTS (SELECT 1 FROM content.ingestion_batch b WHERE b.id = @batch AND b.declared_form = 'conversation') "
        + "OR NOT EXISTS (SELECT 1 FROM content.item_marker i WHERE i.marker = u.marker))";

    /// <summary>Holds for the batch the markers given that no batch holds, and returns them: a marker held already, by this batch or another, is not among them.</summary>
    internal const string InsertMarkersWon =
        "INSERT INTO content.marker_in_use (domain_id, batch_id, marker, kind) SELECT @domain, @batch, m, CASE split_part(m, '_', 1) WHEN 'PESSOA' THEN 'person' "
        + "WHEN 'LUGAR' THEN 'place' WHEN 'ORGANIZACAO' THEN 'organization' END FROM unnest(@markers::text[]) AS t(m) ON CONFLICT DO NOTHING RETURNING marker";

    /// <summary>The batch of the item, whose conversation holds its markers.</summary>
    internal const string ReadItemBatch = "SELECT batch_id FROM content.item_text WHERE id = @item";

    /// <summary>Gives the item its markers, saying which stand for an author; a marker the item holds already is kept as it is.</summary>
    internal const string InsertItemMarkers =
        "INSERT INTO content.item_marker (domain_id, item_id, marker, author) SELECT @domain, @item, m, a FROM unnest(@markers::text[], @authors::boolean[]) AS t(m, a) "
        + "ON CONFLICT (item_id, marker) DO NOTHING";

    /// <summary>Takes from the item the markers its text no longer holds; they stay held in the installation, so none comes back in another conversation.</summary>
    internal const string RemoveItemMarkersGone = "DELETE FROM content.item_marker WHERE item_id = @item AND marker <> ALL(@markers::text[])";

    /// <summary>Removes the markers of the items of a batch just rejected, before its maps and its items; the markers stay held in the installation.</summary>
    internal const string RemoveBatchItemMarkers = "DELETE FROM content.item_marker m USING content.item_text i WHERE i.id = m.item_id AND i.batch_id = @id";

    /// <summary>Empties the markers of an item, with the item; they stay held in the installation.</summary>
    internal const string EmptyItemMarkers = "DELETE FROM content.item_marker WHERE item_id = @id";

    /// <summary>
    /// Whether some item of the batch holds a pseudonymized text, asked when it is accepted, so that the event of the pseudonymization goes with the acceptance; the database answers by the
    /// function its trigger of the acceptance asks, in the domain of the transaction; with no domain declared it returns no row.
    /// </summary>
    internal const string ReadBatchPseudonymized = "SELECT public.batch_holds_pseudonymized(@id, d) FROM public.declared_domain() AS d WHERE d IS NOT NULL";

    // The statements of the revelation of a marker: a row that is only added, whether the item still holds its text, and its map, read only after the event.
    /// <summary>Writes the revelation by the authorization; the database lets it through only while the authorization holds, once, and with its event. No row when another took it.</summary>
    internal const string InsertReversalRevelation =
        "INSERT INTO content.reversal_revelation (domain_id, authorization_id) VALUES (@domain, @authorization) ON CONFLICT (authorization_id) DO NOTHING RETURNING id";

    /// <summary>True when the item still holds its text; false when it was emptied, and no row when the domain holds no such item.</summary>
    internal const string ReadItemHeld = "SELECT emptied_at IS NULL FROM content.item_text WHERE id = @item";

    /// <summary>The map of the item that still holds its entries, the newest; no row when there is none.</summary>
    internal const string ReadMapOfItem = "SELECT id FROM content.reversal_map WHERE item_id = @item AND emptied_at IS NULL ORDER BY id DESC LIMIT 1";

    // The statements of the request to reverse a marker: rows that are only added, and where a request stands, read from its rows and its events at the moment of the
    // database.
    /// <summary>
    /// The requests with where each stands at the moment of the database, the only clock of the term, and how many the reading leaves, which a condition narrows; the last
    /// authorization says whether the request is authorized, expired or revealed, unless the request was declined.
    /// </summary>
    internal const string ReadReversalStanding =
        "SELECT s.id, s.item_id, s.marker, s.term_days, s.requested_by, s.requested_at, s.authorized_by, s.valid_until, s.state, s.authorization_id, s.revealed_at, count(*) OVER () "
        + "FROM (SELECT r.id, r.item_id, r.marker, r.term_days, r.requested_by, r.requested_at, a.authorized_by, a.valid_until, a.id AS authorization_id, a.revealed_at, "
        + "CASE WHEN EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'reversal_request' AND e.item_id = r.id AND e.step = 'reversal_declined') THEN 'declined' "
        + "WHEN a.revealed_at IS NOT NULL THEN 'revealed' WHEN a.valid_until IS NULL THEN 'pending' "
        + "WHEN a.valid_until > pg_catalog.now() THEN 'authorized' ELSE 'expired' END AS state "
        + "FROM content.reversal_request r LEFT JOIN LATERAL (SELECT z.id, z.authorized_by, z.valid_until, v.revealed_at FROM content.reversal_authorization z "
        + "LEFT JOIN content.reversal_revelation v ON v.authorization_id = z.id WHERE z.request_id = r.id ORDER BY z.id DESC LIMIT 1) a ON true) s";

    /// <summary>The requests, authorizations and revelations of the domain declared, as the database writes them, for the copy of the data: the sealed columns never opened.</summary>
    internal const string ReadCopyReversalRequest = "SELECT pg_catalog.to_jsonb(t)::text FROM content.reversal_request t ORDER BY id";

    internal const string ReadCopyReversalAuthorization = "SELECT pg_catalog.to_jsonb(t)::text FROM content.reversal_authorization t ORDER BY id";

    internal const string ReadCopyReversalRevelation = "SELECT pg_catalog.to_jsonb(t)::text FROM content.reversal_revelation t ORDER BY id";

    /// <summary>The marker among those of the item; no row when it is not.</summary>
    internal const string ReadReversalMarkerInItem = "SELECT 1 FROM content.item_marker WHERE item_id = @item AND marker = @marker";

    /// <summary>A request, with where it stands.</summary>
    internal const string ReadReversalRequest = ReadReversalStanding + " WHERE s.id = @id";

    /// <summary>A page of the requests of the person, or of the others' that wait for a decision, narrowed by item and by state, with how many the list leaves.</summary>
    internal const string ReadReversalRequests =
        ReadReversalStanding + " WHERE CASE WHEN @mine THEN s.requested_by = @person ELSE s.requested_by <> @person AND s.state IN ('pending', 'expired') END "
        + "AND (@item::bigint IS NULL OR s.item_id = @item) AND (@state::text IS NULL OR s.state = lower(@state)) ORDER BY s.id DESC LIMIT @size OFFSET @skip";

    /// <summary>Why the request asks and what for, sealed, as a reading of one row selects it.</summary>
    internal const string ReadReversalRequestText = "SELECT justification, false, dek_epoch, dek_wrapped FROM content.reversal_request WHERE id = @id";

    /// <summary>Writes a request; the database lets it through only with its event in the same transaction.</summary>
    internal const string InsertReversalRequest =
        "INSERT INTO content.reversal_request (domain_id, item_id, marker, requested_by, term_days, justification, dek_epoch, dek_wrapped) "
        + "VALUES (@domain, @item, @marker, @person, @term, @justification, @epoch, @wrapped) RETURNING id";

    /// <summary>The keys, wrapped, that an epoch older than the newest wraps, among the requests; a page of them.</summary>
    internal const string ReadOlderRequestKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.reversal_request WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    internal const string ReadRequestKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.reversal_request WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of a request; only the wrapped key and its epoch change.</summary>
    internal const string RewrapRequestKey = "UPDATE content.reversal_request SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";

    /// <summary>Writes an authorization; the database refuses one by who asked, one not to come and a second in force, and lets it through only with its event.</summary>
    internal const string InsertReversalAuthorization =
        "INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, valid_until) VALUES (@domain, @request, @person, @until) RETURNING id";

    // The statements of the review of the sample that the database itself guards against an item without the pseudonymized text.
    /// <summary>
    /// Records the clean review of the approval, for an open batch whose sample was drawn and not reviewed, only if every item of the sample has the pseudonymized text and none is withheld,
    /// so that an item that loses it after the check writes nothing.
    /// </summary>
    internal const string CloseBatchApproval =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND public.batch_sample_pseudonymized(id, domain_id, cardinality(string_to_array(review_sample, ','))) "
        + "AND NOT public.batch_sample_withheld(id, domain_id, cardinality(string_to_array(review_sample, ',')))";

    /// <summary>
    /// Records the review that stopped at an item without the pseudonymized text and rejects the batch with it, in the one statement, only at the first item of the sample without the
    /// text and at a place the review reached (issue 946), and never at a withheld item.
    /// </summary>
    internal const string CloseBatchReviewAbsent =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive "
        + "WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND @place BETWEEN 1 AND least(reviewed_position + 1, cardinality(string_to_array(review_sample, ','))) "
        + "AND NOT public.batch_sample_pseudonymized(id, domain_id, @place) AND public.batch_sample_pseudonymized(id, domain_id, @place - 1) "
        + "AND NOT public.batch_sample_item_withheld(id, domain_id, @place)";

    /// <summary>
    /// Records the review that stopped at a withheld item and rejects the batch with it, in the one statement, only at the first withheld item of the sample and at a place the review
    /// reached.
    /// </summary>
    internal const string CloseBatchReviewWithheld =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive "
        + "WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND @place BETWEEN 1 AND least(reviewed_position + 1, cardinality(string_to_array(review_sample, ','))) "
        + "AND public.batch_sample_item_withheld(id, domain_id, @place) AND NOT public.batch_sample_withheld(id, domain_id, @place - 1)";
}
