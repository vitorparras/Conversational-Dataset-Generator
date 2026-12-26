namespace Core.Persistence.Content;

/// <summary>The statements of the rerun of the sanitization (0064): the queue of the domain declared and the change of the sanitization of an item, never a word of it.</summary>
// A part of its own: the version insert repeats here, and with the one of InsertItemText in a file it is S1192; a fragment of it would have to be a query of the list.
public static partial class ContentQueries
{
    /// <summary>The requests of the rerun of the domain declared and their items, in whatever state each is, as the database writes them, for the copy of the data.</summary>
    internal const string ReadCopySanitizationRerun = "SELECT pg_catalog.to_jsonb(t)::text FROM content.sanitization_rerun t ORDER BY id";

    internal const string ReadCopySanitizationRerunItem = "SELECT pg_catalog.to_jsonb(t)::text FROM content.sanitization_rerun_item t ORDER BY id";

    /// <summary>The newest open request, with the version it reruns to: one with an item not concluded.</summary>
    internal const string ReadRerunOpen =
        "SELECT r.id, r.target_version FROM content.sanitization_rerun r "
        + "WHERE EXISTS (SELECT 1 FROM content.sanitization_rerun_item q WHERE q.rerun_id = r.id AND q.state <> 'done') ORDER BY r.id DESC LIMIT 1";

    /// <summary>
    /// How many items a request to the version would queue, no row when none: of an accepted batch, not emptied, of another version or stored before the coreference, with no map,
    /// which the version in force also gives its first pseudonymized text (issue 102, F3), and in no open request, not even concluded in one; no sealed column is looked into.
    /// </summary>
    internal const string ReadRerunPending =
        "SELECT count(*) FROM content.item_text i JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id "
        + "WHERE b.state = 'accepted' AND i.emptied_at IS NULL AND (i.sanitization_version IS DISTINCT FROM @version "
        + "OR NOT EXISTS (SELECT 1 FROM content.reversal_map m WHERE m.item_id = i.id AND m.emptied_at IS NULL)) "
        + "AND NOT EXISTS (SELECT 1 FROM content.sanitization_rerun_item q WHERE q.item_id = i.id "
        + "AND EXISTS (SELECT 1 FROM content.sanitization_rerun_item o WHERE o.rerun_id = q.rerun_id AND o.state <> 'done')) HAVING count(*) > 0";

    /// <summary>
    /// Writes the request, unless it is given the open one, and the version once per domain, and queues in the request every item <see cref="ReadRerunPending"/> counts, in the
    /// order they came in, which is the one the worker takes them in; answers the request.
    /// </summary>
    internal const string InsertSanitizationRerun =
        "WITH version AS (INSERT INTO content.sanitization_version (domain_id, version, steps) SELECT @domain::integer, @version::text, @steps::text WHERE @version::text IS NOT NULL "
        + "ON CONFLICT (version, domain_id) DO NOTHING), "
        + "rerun AS (INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by, requested_at) "
        + "SELECT @domain::integer, @version::text, @person::bigint, @now::timestamptz WHERE @rerun::bigint IS NULL RETURNING id), "
        + "target AS (SELECT id FROM rerun UNION ALL SELECT @rerun::bigint WHERE @rerun::bigint IS NOT NULL), "
        + "queued AS (INSERT INTO content.sanitization_rerun_item (domain_id, rerun_id, item_id) SELECT @domain, target.id, i.id FROM target, content.item_text i "
        + "JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id WHERE b.state = 'accepted' AND i.emptied_at IS NULL "
        + "AND (i.sanitization_version IS DISTINCT FROM @version OR NOT EXISTS (SELECT 1 FROM content.reversal_map m "
        + "WHERE m.item_id = i.id AND m.emptied_at IS NULL)) AND NOT EXISTS (SELECT 1 FROM content.sanitization_rerun_item q WHERE q.item_id = i.id "
        + "AND EXISTS (SELECT 1 FROM content.sanitization_rerun_item o WHERE o.rerun_id = q.rerun_id AND o.state <> 'done')) "
        + "ORDER BY i.id RETURNING rerun_id) SELECT id FROM target";

    /// <summary>Concludes as superseded the items not concluded of the requests to another version, answering each item and the version its request reran to.</summary>
    internal const string CloseRerunSuperseded =
        "UPDATE content.sanitization_rerun_item q SET state = 'done', result = 'superseded', concluded_at = @now::timestamptz, hold_until = NULL "
        + "FROM content.sanitization_rerun r WHERE r.id = q.rerun_id AND r.target_version <> @version AND q.state <> 'done' RETURNING q.item_id, r.target_version";

    /// <summary>Concludes as refused the items of the version whose hold expired at the last try, which spends it; answers each item.</summary>
    internal const string CloseRerunExhausted =
        "UPDATE content.sanitization_rerun_item q SET state = 'done', result = 'refused', refusal = 'failed', concluded_at = @now::timestamptz, hold_until = NULL, tries = q.tries + 1 "
        + "FROM content.sanitization_rerun r WHERE r.id = q.rerun_id AND r.target_version = @version AND q.state = 'held' AND q.hold_until <= @now::timestamptz "
        + "AND q.tries + 1 >= @tries::integer RETURNING q.item_id";

    /// <summary>Holds one item of the version until the moment given, queued or whose hold expired, which spends a try; one no other session holds the lock of.</summary>
    /// <remarks>The choice is a scalar subquery, read once: joined, the planner may read it once for each row, and each reading holds one more item.</remarks>
    internal const string CloseRerunHold =
        "UPDATE content.sanitization_rerun_item q SET state = 'held', hold_until = @until::timestamptz, tries = q.tries + (q.state = 'held')::integer "
        + "WHERE q.id = (SELECT c.id FROM content.sanitization_rerun_item c JOIN content.sanitization_rerun r ON r.id = c.rerun_id WHERE r.target_version = @version "
        + "AND (c.state = 'queued' OR (c.state = 'held' AND c.hold_until <= @now::timestamptz)) ORDER BY c.id LIMIT 1 FOR UPDATE OF c SKIP LOCKED) "
        + "RETURNING q.id, q.rerun_id, q.item_id, q.hold_until, q.tries";

    /// <summary>Gives back to the queue an item still under the hold given, spending no try.</summary>
    internal const string CloseRerunReturned =
        "UPDATE content.sanitization_rerun_item SET state = 'queued', hold_until = NULL WHERE id = @entry AND state = 'held' AND hold_until = @held::timestamptz RETURNING state";

    /// <summary>Spends a try of an item still under the hold given: back to the queue, or refused at the last try; answers the state it is left in.</summary>
    internal const string CloseRerunFailed =
        "UPDATE content.sanitization_rerun_item SET tries = tries + 1, hold_until = NULL, state = CASE WHEN tries + 1 >= @tries::integer THEN 'done' ELSE 'queued' END, "
        + "result = CASE WHEN tries + 1 >= @tries::integer THEN 'refused' END, refusal = CASE WHEN tries + 1 >= @tries::integer THEN 'failed' END, "
        + "concluded_at = CASE WHEN tries + 1 >= @tries::integer THEN @now::timestamptz END WHERE id = @entry AND state = 'held' AND hold_until = @held::timestamptz RETURNING state";

    /// <summary>Concludes an item still under the hold given, with its result, the reason of a refusal and the versions of the recognizer of a new analysis.</summary>
    internal const string CloseRerunItem =
        "UPDATE content.sanitization_rerun_item SET state = 'done', result = @result::text, refusal = @refusal::text, concluded_at = @now::timestamptz, hold_until = NULL, "
        + "model_version = @model::text, contract_version = @contract::text "
        + "WHERE id = @entry AND state = 'held' AND hold_until = @held::timestamptz RETURNING id";

    /// <summary>
    /// What the rerun reads of an item not emptied: the sealed raw text, occurrences and sanitized text, the version, and the key wrapped with its epoch, then the sealed entries of its
    /// map not emptied, their key and the id of the map, none when the item is not pseudonymized.
    /// </summary>
    internal const string ReadResanitizationSource =
        "SELECT i.raw_text, i.occurrences, i.sanitized_text, i.sanitization_version, i.dek_epoch, i.dek_wrapped, m.entries, m.dek_epoch, m.dek_wrapped, m.id FROM content.item_text i "
        + "LEFT JOIN content.reversal_map m ON m.item_id = i.id AND m.emptied_at IS NULL WHERE i.id = @id AND i.emptied_at IS NULL";

    /// <summary>
    /// The items of the batch of an item, in the order they came in: the id, whether it was emptied, the id of its map not emptied, none when it holds none, and whether the batch is a
    /// conversation; no text.
    /// </summary>
    internal const string ReadRerunBatch =
        "SELECT o.id, o.emptied_at IS NOT NULL, m.id, coalesce(b.declared_form = 'conversation', false) FROM content.item_text i JOIN content.item_text o ON o.batch_id = i.batch_id "
        + "AND o.domain_id = i.domain_id JOIN content.ingestion_batch b ON b.id = i.batch_id LEFT JOIN content.reversal_map m ON m.item_id = o.id AND m.emptied_at IS NULL "
        + "WHERE i.id = @id ORDER BY o.id";

    /// <summary>The sealed sanitized text, cleared or not, whether it was emptied and the wrapped key with its epoch, of the item under the hold given while it lasts by the clock given.</summary>
    internal const string ReadHeldSanitizedText = "SELECT sanitized_text, emptied_at IS NOT NULL, dek_epoch, dek_wrapped FROM content.item_text i WHERE id = @id AND EXISTS (SELECT 1 "
        + "FROM content.sanitization_rerun_item q WHERE q.id = @entry AND q.item_id = i.id AND q.state = 'held' AND q.hold_until = @held::timestamptz AND q.hold_until > @now::timestamptz)";

    /// <summary>
    /// Writes the new sanitization of an item not emptied, its version once per domain, and its new pseudonymized text when it has one, and answers the item written, none when it was
    /// emptied; the database lets it through only with the rerun in the same transaction.
    /// </summary>
    internal const string CloseItemResanitization =
        "WITH version AS (INSERT INTO content.sanitization_version (domain_id, version, steps) SELECT @domain::integer, @version::text, @steps::text WHERE @version::text IS NOT NULL "
        + "ON CONFLICT (version, domain_id) DO NOTHING) UPDATE content.item_text SET sanitized_text = @sanitized, sanitization_version = @version, sanitization_trail = @trail, "
        + "sanitization_counts = @counts, sanitization_untreated = @untreated, pseudonymized_text = coalesce(@pseudonymized, pseudonymized_text) WHERE id = @id AND emptied_at IS NULL "
        + "RETURNING id";

    /// <summary>As <see cref="CloseItemResanitization"/>, keeping the sanitized text, which the rerun produced again as it was.</summary>
    internal const string CloseItemRecount =
        "WITH version AS (INSERT INTO content.sanitization_version (domain_id, version, steps) SELECT @domain::integer, @version::text, @steps::text WHERE @version::text IS NOT NULL "
        + "ON CONFLICT (version, domain_id) DO NOTHING) UPDATE content.item_text SET sanitization_version = @version, sanitization_trail = @trail, "
        + "sanitization_counts = @counts, sanitization_untreated = @untreated WHERE id = @id AND emptied_at IS NULL RETURNING id";

    /// <summary>
    /// As <see cref="CloseItemRecount"/>, with the first pseudonymized text of an item stored before the coreference (issue 102, F3); only this one names the column, so that an item
    /// pseudonymized whose text is the same is not asked for a new map.
    /// </summary>
    internal const string CloseItemFirstRecount =
        "WITH version AS (INSERT INTO content.sanitization_version (domain_id, version, steps) "
        + "SELECT @domain::integer, @version::text, @steps::text WHERE @version::text IS NOT NULL ON CONFLICT (version, domain_id) DO NOTHING) "
        + "UPDATE content.item_text SET sanitization_version = @version, sanitization_trail = @trail, sanitization_counts = @counts, sanitization_untreated = @untreated, "
        + "pseudonymized_text = @pseudonymized WHERE id = @id AND emptied_at IS NULL RETURNING id";

    /// <summary>How many items of the accepted batches, not emptied, each version holds, and how many of them hold no map, the most recent first and the items with none last.</summary>
    internal const string ReadRerunSituation =
        "SELECT i.sanitization_version, count(*), count(*) FILTER (WHERE NOT EXISTS (SELECT 1 FROM content.reversal_map m WHERE m.item_id = i.id AND m.emptied_at IS NULL)) "
        + "FROM content.item_text i JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id "
        + "LEFT JOIN content.sanitization_version v ON v.version = i.sanitization_version AND v.domain_id = i.domain_id "
        + "WHERE b.state = 'accepted' AND i.emptied_at IS NULL GROUP BY i.sanitization_version, v.id ORDER BY v.id DESC NULLS LAST";

    /// <summary>A request: its version, when it was asked, its items by state and by result, and when the last one was concluded.</summary>
    internal const string ReadRerunProgress =
        "SELECT r.target_version, r.requested_at, count(*) FILTER (WHERE q.state = 'queued'), count(*) FILTER (WHERE q.state = 'held'), "
        + "count(*) FILTER (WHERE q.result = 'identical'), count(*) FILTER (WHERE q.result = 'replaced'), count(*) FILTER (WHERE q.result = 'refused'), "
        + "count(*) FILTER (WHERE q.result = 'superseded'), max(q.concluded_at) "
        + "FROM content.sanitization_rerun r JOIN content.sanitization_rerun_item q ON q.rerun_id = r.id WHERE r.id = @rerun GROUP BY r.id";

    /// <summary>The items a request refused, each with its batch and the reason, in the order they were queued.</summary>
    internal const string ReadRerunRefusals =
        "SELECT q.item_id, i.batch_id, q.refusal FROM content.sanitization_rerun_item q JOIN content.item_text i ON i.id = q.item_id "
        + "WHERE q.rerun_id = @rerun AND q.result = 'refused' ORDER BY q.id";
}
