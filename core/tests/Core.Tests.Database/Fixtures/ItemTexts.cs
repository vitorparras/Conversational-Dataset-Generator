using System.Security.Cryptography;
using Core.Persistence.Content;
using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The texts of an item for the tests that are not about the occurrences: the decision is explicit, and it is that no occurrence was found.</summary>
public static class ItemTexts
{
    /// <summary>How many markers eight digits write.</summary>
    private const int Markers = 100_000_000;

    private static int lastMarker = RandomNumberGenerator.GetInt32(Markers);

    /// <summary>The steps of the sanitization the tests declare: one step, in its first version.</summary>
    public static readonly string Steps = "destinations@1";

    /// <summary>The version of <see cref="Steps"/>: the SHA-256 of the list, in lowercase hexadecimal.</summary>
    public static readonly string Version = "49ca4d5854062508ba965bbec6169a7898d926b3570c4deae45250f5a36d8700";

    /// <summary>The statement that records <see cref="Steps"/> as a version of the domain, for the tests that write an item with its sanitized text by hand.</summary>
    /// <param name="domain">The domain the version is recorded in.</param>
    public static string VersionRow(int domain) =>
        $"INSERT INTO content.sanitization_version (domain_id, version, steps) VALUES ({domain}, '{Version}', '{Steps}') ON CONFLICT DO NOTHING";

    /// <summary>
    /// The statement that clears each item not emptied the transaction wrote, for the version it holds, as the writer of the system does in the transaction that writes the
    /// text: a test that writes or changes the text of an item by hand runs it after the write, in the same transaction. It is a block, so it adds no row to the count of a command.
    /// </summary>
    internal const string Clearance =
        "DO $clear$ BEGIN INSERT INTO content.item_cleared (domain_id, item_id, version) SELECT domain_id, id, sanitization_version FROM content.item_text "
        + "WHERE xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND emptied_at IS NULL AND sanitization_version IS NOT NULL ON CONFLICT (item_id) DO NOTHING; END $clear$";

    /// <summary>How each trigger that holds the clearance of an item is enabled: a test of the clearance checks first that all fire for every role, and turns none off.</summary>
    internal const string ClearanceTriggers =
        "SELECT string_agg(tgname::text || ':' || tgenabled::text, ',' ORDER BY tgname) FROM pg_catalog.pg_trigger "
        + "WHERE tgname IN ('batch_passes_no_withheld_item', 'item_cleared_with_its_write', 'item_text_change_withholds')";

    /// <summary>What <see cref="ClearanceTriggers"/> answers when every one of them fires always.</summary>
    internal const string ClearanceTriggersAlways = "batch_passes_no_withheld_item:A,item_cleared_with_its_write:A,item_text_change_withholds:A";

    /// <summary>
    /// How the trigger that holds each change of a batch to its order and its event is enabled: a test of a refusal at a withheld item checks first that it answers A, so it fires for
    /// every role, and never turns it off.
    /// </summary>
    internal const string BatchChangeTrigger =
        "SELECT tgenabled::text FROM pg_catalog.pg_trigger WHERE tgname = 'batch_change_needs_event' AND tgrelid = 'content.ingestion_batch'::regclass";

    /// <summary>
    /// How many items of the batch are not cleared for the version they hold: a test of a withheld item reads it right after it withholds the item, so the item it acts on is shown
    /// withheld, and the only one, before it acts. It reads the texts, so it runs under the domain or as the superuser.
    /// </summary>
    internal const string WithheldItems =
        "SELECT count(*) FROM content.item_text t WHERE t.batch_id = @batch "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = t.id AND c.version = t.sanitization_version)";

    /// <summary>The texts of an item that only has the raw text, with an empty list of occurrences as the decision.</summary>
    /// <param name="raw">The text as it arrived.</param>
    public static NewItemText Of(string raw) => new(raw, null, []);

    /// <summary>The texts of an item with the raw and the sanitized text, with an empty list of occurrences as the decision.</summary>
    /// <param name="raw">The text as it arrived.</param>
    /// <param name="sanitized">The sanitized text.</param>
    public static NewItemText Of(string raw, string sanitized) => new(raw, null, []) { Sanitization = Sanitization(sanitized) };

    /// <summary>
    /// The texts of an item with the raw, the sanitized and the pseudonymized text and no map, with an empty list of occurrences as the decision: the database refuses it at the commit
    /// for want of a map, so it serves the test of that refusal, or one that gives it a map before writing it. A test that wants the item written takes <see cref="PseudonymizedItem"/>.
    /// </summary>
    /// <param name="raw">The text as it arrived.</param>
    /// <param name="sanitized">The sanitized text.</param>
    /// <param name="pseudonymized">The pseudonymized text.</param>
    public static NewItemText Of(string raw, string sanitized, string pseudonymized) => new(raw, pseudonymized, []) { Sanitization = Sanitization(sanitized) };

    /// <summary>
    /// The texts of a pseudonymized item, with an empty list of occurrences as the decision and the map that reverses it: one entry under a marker drawn for the test, since a marker is
    /// held once in the installation and the tests share the database. Only the path that writes the item with its map takes it.
    /// </summary>
    /// <param name="raw">The text as it arrived.</param>
    /// <param name="sanitized">The sanitized text; null while it does not exist.</param>
    /// <param name="pseudonymized">The pseudonymized text.</param>
    public static NewItemText PseudonymizedItem(string raw, string? sanitized, string pseudonymized) =>
        new(raw, pseudonymized, [])
        {
            Sanitization = sanitized is null ? null : Sanitization(sanitized),
            Map = [new NewMapEntry(Marker(), "original sintetico zqx", false, OccurrenceDestination.Pseudonymize)],
        };

    /// <summary>
    /// The statements that write so many items of one sealed byte, each with its map, in the batch seeded for the domain, as the owner and in one transaction: a pseudonymized text is
    /// held only with a map written in the same transaction.
    /// </summary>
    /// <param name="domain">The domain, whose batch holds the same number.</param>
    /// <param name="count">How many items.</param>
    public static string[] Rows(int domain, int count) =>
    [
        $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{domain}', true)",
        VersionRow(domain),
        "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + $"sanitization_counts) SELECT {domain}, {domain}, '\x01', '\x02', '\x05', 1, '\x03', '{Version}', '\x04', '{{0}}' FROM generate_series(1, {count})",
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) "
        + $"SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text WHERE domain_id = {domain}",
    ];

    /// <summary>
    /// A marker of a person this process has not given yet: two items of a batch may not hold the same one. The first is drawn at random, so that processes sharing the database start apart.
    /// </summary>
    public static string Marker() => $"PESSOA_{(uint)Interlocked.Increment(ref lastMarker) % Markers:D8}";

    /// <summary>What a sanitization of one step that made no edit leaves with an item, with the sanitized text given.</summary>
    /// <param name="sanitized">The sanitized text.</param>
    public static ItemSanitization Sanitization(string sanitized)
    {
        ArgumentNullException.ThrowIfNull(sanitized);
        return new() { Text = sanitized, Version = Version, Steps = Steps, Trail = $$"""{"raw":{{sanitized.Length}},"steps":[[]]}""", Counts = [0], Untreated = [0] };
    }
}
