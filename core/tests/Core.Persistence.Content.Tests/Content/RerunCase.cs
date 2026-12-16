using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// What the tests of the rerun share, in the domain of one test: items written into its accepted batch, the queue and the rerun over a clock the test moves, the rerun as the domain would answer it,
/// and the readings of conference, by the pieces of production where one exists and as the owner only for what none of them shows.
/// </summary>
internal sealed class RerunCase
{
    /// <summary>The steps the rerun reruns to, and their version: another list than the one the items were written with.</summary>
    public const string TargetSteps = "destinations@1\nzqx_rerun@1";

    /// <summary>A third list, for a request that comes after a change of the steps.</summary>
    public const string LaterSteps = "destinations@1\nzqx_rerun@2";

    /// <summary>The raw text of every item the case writes.</summary>
    public const string Raw = "texto bruto sintetico zqx";

    private readonly ScratchDatabase database;
    private readonly NpgsqlDataSource application;
    private readonly SyntheticCustody custody;

    internal RerunCase(ScratchDatabase database, NpgsqlDataSource application, SyntheticCustody custody, int domainId)
    {
        this.database = database;
        this.application = application;
        this.custody = custody;
        DomainId = domainId;
        Queue = new SanitizationReruns(application, Clock);
        Reader = new ProtectedContentReader(application, custody.Content, new CustodyChain(application));
        Resanitizer = new ItemResanitizer(application, custody.Content, Reader, Clock);
    }

    public static string Target { get; } = VersionOf(TargetSteps);

    public static string Later { get; } = VersionOf(LaterSteps);

    public int DomainId { get; }

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public SanitizationReruns Queue { get; }

    public ItemResanitizer Resanitizer { get; }

    /// <summary>The reader of production the rerun opens the item with.</summary>
    public ProtectedContentReader Reader { get; }

    /// <summary>The database as the application reaches it, for what is written beside the rerun.</summary>
    public NpgsqlDataSource Application => application;

    /// <summary>Seals and opens the texts of the case.</summary>
    public ProtectedContent Content => custody.Content;

    /// <summary>Opens the texts of the items to a person, as production does.</summary>
    public MaterialReader Material => new(application, custody.Content);

    /// <summary>The doubts about a term, sealed with the custody of the case.</summary>
    public GlossaryDoubts Doubts => new(application, custody.Content, TimeProvider.System);

    /// <summary>The glossary, sealed with the custody of the case.</summary>
    public GlossaryEntries Glossary => new(application, custody.Content, new ExampleCheck(application, Reader));

    /// <summary>The queue of another worker, over the same database and the same clock.</summary>
    public SanitizationReruns OtherQueue() => new(application, Clock);

    /// <summary>The version of a list of steps: the SHA-256 of the list, in lowercase hexadecimal.</summary>
    public static string VersionOf(string steps) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(steps)));

    /// <summary>What the domain answers for the item under the target: the text given, and whether it is the one the item holds.</summary>
    public static Func<RerunSource, Resanitized> Rerunning(string text, string? version = null) => source => new Resanitized(
        text,
        version ?? Target,
        version is null ? TargetSteps : ItemTexts.Steps,
        $$"""{"raw":{{source.Raw.Length}},"steps":[[],[]]}""",
        version is null ? [1, 0] : [0],
        version is null ? [0, 2] : [0],
        string.Equals(text, source.StoredText, StringComparison.Ordinal));

    /// <summary>An item of <see cref="Raw"/>, or of the raw text given, of the accepted batch of the domain or of the batch given, sanitized by the list the tests of the content write with.</summary>
    public Task<long> ItemAsync(string sanitized, long? batch = null, string raw = Raw) =>
        new ContentWriter(application, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddItemTextAsync(DomainId, batch ?? DomainId, ItemTexts.Of(raw, sanitized), TestContext.Current.CancellationToken);

    /// <summary>An item of <see cref="Raw"/> of the accepted batch of the domain, as <see cref="ItemAsync"/> writes it, with the versions of the recognizer of its analysis.</summary>
    public Task<long> AnalysedItemAsync(string sanitized, string model, string contract) => new ContentWriter(application, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddItemTextAsync(
        DomainId, DomainId, ItemTexts.Of(Raw, sanitized) with { ModelVersion = model, ContractVersion = contract }, TestContext.Current.CancellationToken);

    /// <summary>An item of the accepted batch of the domain written before the destinations were decided: with no occurrences and no sanitization.</summary>
    public Task<long> UndecidedItemAsync() =>
        new ContentWriter(application, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddItemTextAsync(DomainId, DomainId, new NewItemText(Raw), TestContext.Current.CancellationToken);

    /// <summary>A pseudonymized item of the accepted batch of the domain, with its map and its markers, as the writer answers it: written, or the markers held already.</summary>
    public Task<PseudonymizedWrite> PseudonymizedAsync(NewItemText item, long? batch = null) =>
        new ContentWriter(application, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddPseudonymizedItemAsync(DomainId, batch ?? DomainId, item, TestContext.Current.CancellationToken);

    /// <summary>A second accepted batch of the domain, seeded by the owner as the first one is, for an item of another conversation.</summary>
    public async Task<long> AnotherBatchAsync()
    {
        await database.RunAsOwnerAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{DomainId}', false)",
            $"INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition, closed_at) SELECT {DomainId}, 'accepted', min(id), 'restrita', now() FROM public.person",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event");
        return long.Parse(await OwnerTextAsync($"SELECT max(id)::text FROM content.ingestion_batch WHERE domain_id = {DomainId} AND id <> @item", DomainId), CultureInfo.InvariantCulture);
    }

    /// <summary>The markers the item holds, each with whether it stands for an author, then the ones the domain holds in the installation, read as the owner.</summary>
    public Task<string> MarkersOfAsync(long item) => OwnerTextAsync(
        "SELECT coalesce((SELECT string_agg(marker || ':' || author, ',' ORDER BY marker) FROM content.item_marker WHERE item_id = @item), '') || '|' || "
        + "coalesce((SELECT string_agg(marker, ',' ORDER BY marker) FROM content.marker_in_use WHERE domain_id = current_setting('app.domain')::int), '')",
        item);

    /// <summary>The request of the curator to rerun the domain to the steps given.</summary>
    public async Task<RerunResult> RequestAsync(string steps = TargetSteps, SanitizationReruns? queue = null) =>
        await (queue ?? Queue).RequestAsync(new RerunRequest(DomainId, await CuratorAsync(), VersionOf(steps), steps), TestContext.Current.CancellationToken);

    /// <summary>The item a worker of the target takes, which must be there.</summary>
    public async Task<RerunHold> TakenAsync()
    {
        var hold = await Queue.TakeAsync(DomainId, Target, TestContext.Current.CancellationToken);
        return Assert.NotNull(hold);
    }

    /// <summary>The progress of the request, which must be there.</summary>
    public async Task<RerunProgress> ProgressAsync(long rerunId) =>
        await Queue.ProgressAsync(ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, rerunId, TestContext.Current.CancellationToken) ?? throw new InvalidOperationException("The request was not found.");

    /// <summary>The sanitized text of the item, read by the reader of production.</summary>
    public async Task<string?> SanitizedAsync(long item) =>
        (await new ProtectedContentReader(application, custody.Content, new CustodyChain(application)).ReadAsync(
            new ContentRead(ContentActor.Of(SystemWork.SanitizationRerun), ContentColumns.SanitizedText, DomainId, item), TestContext.Current.CancellationToken)).Text;

    /// <summary>The pseudonymized text of the item, read as the owner and opened with the key of the item, as no reading of production opens it yet; none when it has none.</summary>
    public async Task<string?> PseudonymizedTextAsync(long item)
    {
        var row = (await OwnerTextAsync(
            "SELECT coalesce(encode(pseudonymized_text, 'base64'), '') || ',' || dek_epoch || ',' || encode(dek_wrapped, 'base64') FROM content.item_text WHERE id = @item", item)).Split(',');
        var key = new ContentKey(int.Parse(row[1], CultureInfo.InvariantCulture), Convert.FromBase64String(row[2]));
        return row[0].Length == 0 ? null : custody.Content.Open(ContentColumns.PseudonymizedText, DomainId, Convert.FromBase64String(row[0]), key);
    }

    /// <summary>
    /// Makes the identifier given the one of the next item written, so that an item written later can hold a smaller identifier and the table keeps the items in an order the
    /// identifiers do not give; the database of the class is its own and its tests run one at a time.
    /// </summary>
    public Task NextItemIdentifierAsync(long next) => database.ExecuteAsSuperuserAsync(
        string.Create(CultureInfo.InvariantCulture, $"SELECT setval(pg_get_serial_sequence('content.item_text', 'id'), {next}, false)"));

    /// <summary>
    /// Leaves the planner of the sessions opened from now on only scans of the table in the order it keeps the rows, joined in a nested loop: every index of the items begins with
    /// the identifier, so that a read through one comes in that order whether it asks for it or not. The database is then of no use to another test.
    /// </summary>
    public Task ReadsInTheOrderOfTheTableAsync() => database.ExecuteAsSuperuserAsync(
        "DO $f$ DECLARE setting text; BEGIN FOREACH setting IN ARRAY ARRAY['enable_indexscan', 'enable_indexonlyscan', 'enable_bitmapscan', 'enable_hashjoin', 'enable_mergejoin'] "
        + "LOOP EXECUTE format('ALTER DATABASE %I SET %s = off', current_database(), setting); END LOOP; END $f$");

    /// <summary>The items of the queue in the order the table keeps their entries, which a read with no order of its own follows, read as the owner.</summary>
    public Task<string> QueueTableOrderAsync() => OwnerTextAsync("SELECT string_agg(item_id::text, ',' ORDER BY ctid) FROM content.sanitization_rerun_item WHERE @item = 0", 0);

    /// <summary>Gives the planner the statistics of the queue as it is now.</summary>
    public Task QueueCountedByThePlannerAsync() => database.ExecuteAsSuperuserAsync("ANALYZE content.sanitization_rerun_item");

    /// <summary>The two items given in the order the table keeps them, which a read with no order of its own follows, read as the owner.</summary>
    public Task<string> TableOrderAsync(long item, long other) => OwnerTextAsync(
        string.Create(CultureInfo.InvariantCulture, $"SELECT string_agg(id::text, ',' ORDER BY ctid) FROM content.item_text WHERE id IN (@item, {other})"), item);

    /// <summary>The entries of the map of the item that is not emptied, read as the owner and opened with the key its row names, as the reversal opens them.</summary>
    public async Task<string> MapEntriesAsync(long item)
    {
        var row = (await OwnerTextAsync(
            "SELECT encode(entries, 'base64') || ',' || dek_epoch || ',' || encode(dek_wrapped, 'base64') FROM content.reversal_map WHERE item_id = @item AND emptied_at IS NULL", item)).Split(',');
        var key = new ContentKey(int.Parse(row[1], CultureInfo.InvariantCulture), Convert.FromBase64String(row[2]));
        return custody.Content.Open(ContentColumns.Entries, DomainId, Convert.FromBase64String(row[0]), key);
    }

    /// <summary>The occurrences of the item replaced behind the rerun by the ones given, sealed under its own key: the raw text, the sanitized text and the batch stay as they were.</summary>
    public Task ReplaceOccurrencesAsync(long item, IEnumerable<ItemOccurrence> occurrences) =>
        ReplaceAsync(("content.item_text", "occurrences", "id"), (ContentColumns.Occurrences, OccurrenceJson.Write(occurrences)), item);

    /// <summary>The entries of the map of the item replaced behind the rerun by the ones given, sealed under the key of its row: the item stays as it was.</summary>
    public Task ReplaceMapAsync(long item, IEnumerable<NewMapEntry> entries) =>
        ReplaceAsync(("content.reversal_map", "entries", "item_id"), (ContentColumns.Entries, MapEntryJson.Write(entries)), item);

    /// <summary>How many maps of the item are not emptied, then how many it ever had, read as the owner.</summary>
    public Task<string> MapsOfAsync(long item) => OwnerTextAsync(
        "SELECT count(*) FILTER (WHERE emptied_at IS NULL) || ',' || count(*) FROM content.reversal_map WHERE item_id = @item", item);

    /// <summary>The version the detail of the batch names, read by the counts of production.</summary>
    public async Task<string?> VersionAsync() =>
        (await new BatchCounts(application).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, DomainId, TestContext.Current.CancellationToken)).SanitizationVersion;

    /// <summary>Empties the item, by the curator.</summary>
    public async Task EmptyAsync(long item)
    {
        var emptied = await new ContentEmptier(application).EmptyAsync(
            new ItemEmptying(ContentActor.Person(await CuratorAsync()), DomainId, item, EmptyingMotive.ContractRequirement, "PROT-2026/0846"), TestContext.Current.CancellationToken);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    /// <summary>Declares lost the key of the domain of the purpose given: the one the raw texts are sealed under, unless told otherwise.</summary>
    public async Task DeclareKeyLossAsync(string purpose = "texto-bruto")
    {
        Assert.True(KeyLossScope.TryRead($"{purpose}/{DomainId}/v1", out var scope));
        var declared = await new CustodyChain(application).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), TestContext.Current.CancellationToken);
        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
    }

    /// <summary>The rerun over a custody that holds the labels given and nothing else, as an installation that did not load the others.</summary>
    public ItemResanitizer ResanitizerOver(SyntheticCustody other) => new(application, other.Content, new ProtectedContentReader(application, other.Content, new CustodyChain(application)), Clock);

    /// <summary>
    /// Breaks the chain: an event changed outside the system and a verification that failed and was recorded, after which the chain refuses every event; the database is then of no use to
    /// another test.
    /// </summary>
    public async Task BreakChainAsync()
    {
        await database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1; "
            + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed");
        var failed = await new CustodyVerifier(application, TimeProvider.System).VerifyAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, failed.FirstInconsistent?.Sequence);
    }

    /// <summary>
    /// Makes the chain answer every event of a request as a serialization conflict, counting each try in a sequence that the rollback does not undo; the database is then of no use to
    /// another test.
    /// </summary>
    public Task RequestsAlwaysConflictAsync() => database.ExecuteAsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_request_tries; "
        + "CREATE FUNCTION public.zqx_request_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN PERFORM pg_catalog.nextval('public.zqx_request_tries'); RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
        + "CREATE TRIGGER zqx_request_conflicts BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'sanitization_rerun') "
        + "EXECUTE FUNCTION public.zqx_request_conflicts()");

    /// <summary>How many times a request tried to record its event since <see cref="RequestsAlwaysConflictAsync"/>, read as the superuser.</summary>
    public async Task<long> ConflictedRequestsAsync()
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand("SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM public.zqx_request_tries", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// Makes the chain refuse every access of the clearance as an event that lost the tip of the chain to another, counting each try in a sequence that the rollback does not undo; the
    /// database is then of no use to another test.
    /// </summary>
    public Task ClearancesAlwaysContestedAsync() => database.ExecuteAsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_clearance_tries; "
        + "CREATE FUNCTION public.zqx_clearance_contested() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN PERFORM pg_catalog.nextval('public.zqx_clearance_tries'); RAISE EXCEPTION 'contested' USING ERRCODE = '23505', CONSTRAINT = 'custody_event_previous_digest_key'; END $f$; "
        + "CREATE TRIGGER zqx_clearance_contested BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'item_cleared') "
        + "EXECUTE FUNCTION public.zqx_clearance_contested()");

    /// <summary>How many times the access of a clearance was tried since <see cref="ClearancesAlwaysContestedAsync"/>, read as the superuser.</summary>
    public async Task<long> ContestedClearancesAsync()
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand("SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM public.zqx_clearance_tries", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The events of the clearance of the item, each as step, reason, reference and whether the system wrote it, read as the owner.</summary>
    public Task<string> ClearanceEventsOfAsync(long item) => OwnerTextAsync(
        "SELECT coalesce(string_agg(step || ',' || reason || ',' || coalesce(reference, '-') || ',' || actor_system, ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @item AND step = 'item_cleared'",
        item);

    /// <summary>Makes the chain answer every reading of a sanitized text as a serialization conflict, and no other event; the database is then of no use to another test.</summary>
    public Task SanitizedReadingsAlwaysConflictAsync() => database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_reading_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
        + "CREATE TRIGGER zqx_reading_conflicts BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'sanitized_text_read') "
        + "EXECUTE FUNCTION public.zqx_reading_conflicts()");

    /// <summary>Makes the chain answer the end of every rerun of an item as a serialization conflict, and no other event; the database is then of no use to another test.</summary>
    public Task ResanitizationsAlwaysConflictAsync() => database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_resanitization_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
        + "CREATE TRIGGER zqx_resanitization_conflicts BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'item_resanitized') "
        + "EXECUTE FUNCTION public.zqx_resanitization_conflicts()");

    /// <summary>Makes every reading of a raw text wait two seconds before the chain records it, and no other event; the database is then of no use to another test.</summary>
    public Task RawReadingsWaitTwoSecondsAsync() => database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_reading_waits() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN PERFORM pg_catalog.pg_sleep(2); RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_reading_waits BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'raw_text_read') "
        + "EXECUTE FUNCTION public.zqx_reading_waits()");

    /// <summary>The rerun of this case over another clock.</summary>
    public ItemResanitizer ResanitizerTimedBy(TimeProvider time) => new(application, custody.Content, Reader, time);

    /// <summary>The entry of the item in the queue, read as the owner.</summary>
    public async Task<long> EntryOfAsync(long item) =>
        long.Parse(await OwnerTextAsync("SELECT id::text FROM content.sanitization_rerun_item WHERE item_id = @item", item), CultureInfo.InvariantCulture);

    /// <summary>Another writer of the chain, which takes the link the rerun read.</summary>
    public void AppendElsewhere()
    {
        var other = CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, 1), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);
        Assert.Equal(CustodyOutcome.Appended, new CustodyChain(application).AppendAsync(other, TestContext.Current.CancellationToken).GetAwaiter().GetResult().Outcome);
    }

    /// <summary>The sanitization the row holds, as a digest of its columns, read as the owner: no reading of production shows the trail, the counts and the bytes together.</summary>
    public Task<string> SanitizationOfAsync(long item) => OwnerTextAsync(
        "SELECT md5(concat_ws('|', sanitized_text, sanitization_version, sanitization_trail, sanitization_counts::text, sanitization_untreated::text)) FROM content.item_text WHERE id = @item",
        item);

    /// <summary>The version the item is cleared for, empty while it is withheld, read as the owner.</summary>
    public Task<string> ClearedForAsync(long item) => OwnerTextAsync("SELECT coalesce((SELECT version FROM content.item_cleared WHERE item_id = @item), '')", item);

    /// <summary>How the triggers that hold the clearance are enabled, as <see cref="ItemTexts.ClearanceTriggers"/> answers it.</summary>
    public Task<string> ClearanceTriggersAsync() => OwnerTextAsync(ItemTexts.ClearanceTriggers, 0);

    /// <summary>
    /// The versions of the recognizer the item keeps and those of each row of it in the queue, in the order they were queued, each as model|contract, with - for none, read as the owner.
    /// </summary>
    public Task<string> RecognizerVersionsOfAsync(long item) => OwnerTextAsync(
        "SELECT (SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.item_text WHERE id = @item) || ';' || coalesce((SELECT "
        + "string_agg(coalesce(model_version, '-') || '|' || coalesce(contract_version, '-'), ';' ORDER BY id) FROM content.sanitization_rerun_item WHERE item_id = @item), '')",
        item);

    /// <summary>Runs the statement given over the rows of the item in the queue, by the superuser, with every trigger on.</summary>
    public Task ChangeQueueAsync(string statement, long item) => database.ExecuteAsSuperuserAsync(statement, ("item", item));

    /// <summary>Takes the clearance away from the item as a write of its text by a path that does not clear it, by the superuser, with every trigger on.</summary>
    public Task WithholdAsync(long item) => database.ExecuteAsSuperuserAsync("UPDATE content.item_text SET sanitized_text = sanitized_text WHERE id = @item", ("item", item));

    /// <summary>The events of the rerun of the item, each as kind, step, reason, reference and whether the system wrote it, read as the owner.</summary>
    public Task<string> RerunEventsOfAsync(long item) => OwnerTextAsync(
        "SELECT coalesce(string_agg(item_kind || ',' || step || ',' || reason || ',' || reference || ',' || actor_system, ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @item AND step = 'item_resanitized'",
        item);

    /// <summary>The events of the readings of the sanitized text of the item, each as step, reason and whether the system read it, read as the owner.</summary>
    public Task<string> SanitizedReadingsOfAsync(long item) => OwnerTextAsync(
        "SELECT coalesce(string_agg(step || ',' || reason || ',' || actor_system, ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @item AND step = 'sanitized_text_read'",
        item);

    /// <summary>Marks the annotations of the item stale while its pseudonymized text is being read, as a change of the text that commits between the two would.</summary>
    public Task MarkedStaleWhileReadAsync(long item) => database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_stale_while_read() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN INSERT INTO content.annotation_stale (domain_id, annotation_id) SELECT domain_id, id FROM content.annotation WHERE item_id = NEW.item_id; RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_stale_while_read BEFORE INSERT ON public.custody_event FOR EACH ROW "
        + $"WHEN (NEW.step = 'pseudonymized_text_read' AND NEW.item_id = {item}) EXECUTE FUNCTION public.zqx_stale_while_read()");

    /// <summary>How many readings of the pseudonymized text of the item the chain holds, read as the owner.</summary>
    public Task<string> PseudonymizedReadingsOfAsync(long item) => OwnerTextAsync(
        "SELECT count(*)::text FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @item AND step = 'pseudonymized_text_read'", item);

    /// <summary>The events of the readings of the raw text of the item, each as step, reason and whether the system read it, read as the owner.</summary>
    public Task<string> RawReadingsOfAsync(long item) => OwnerTextAsync(
        "SELECT coalesce(string_agg(step || ',' || reason || ',' || actor_system, ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE item_kind = 'item_text' AND item_id = @item AND step = 'raw_text_read'",
        item);

    /// <summary>The events of the request, each as kind, step, reason, reference and the name of who asked, read as the owner.</summary>
    public Task<string> RequestEventsOfAsync(long rerunId) => OwnerTextAsync(
        "SELECT coalesce(string_agg(e.item_kind || ',' || e.step || ',' || e.reason || ',' || e.reference || ',' || p.name, ';' ORDER BY e.sequence), '') "
        + "FROM public.custody_event e JOIN public.person p ON p.id = e.actor_person_id WHERE e.item_kind = 'sanitization_rerun' AND e.item_id = @item",
        rerunId);

    /// <summary>Runs the statement over the item as the application, under the domain, in a transaction that begins with the statement before, and commits.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    public async Task AsApplicationAsync(string before, string statement, long item)
    {
        await using var transaction = await ContentTransaction.BeginAsync(application, ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, TestContext.Current.CancellationToken);
        foreach (var text in new[] { before, statement }.Where(text => text.Length > 0))
        {
            await using var command = transaction.CreateCommand(text);
            _ = command.Parameters.AddWithValue("item", item);
            _ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A transaction of another request, left open, that queued the item to the version the items hold, as a second worker of the curation would.</summary>
    public async Task<(ContentTransaction Transaction, long RerunId)> QueuedElsewhereAsync(long item)
    {
        var transaction = await ContentTransaction.BeginAsync(application, ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, TestContext.Current.CancellationToken);
        await using var request = transaction.CreateCommand(
            "WITH rerun AS (INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by) VALUES (@domain, @version, @person) RETURNING id) "
            + "INSERT INTO content.sanitization_rerun_item (domain_id, rerun_id, item_id) SELECT @domain, id, @item FROM rerun RETURNING rerun_id");
        _ = request.Parameters.AddWithValue("domain", DomainId);
        _ = request.Parameters.AddWithValue("version", ItemTexts.Version);
        _ = request.Parameters.AddWithValue("person", await CuratorAsync());
        _ = request.Parameters.AddWithValue("item", item);
        return (transaction, (long)(await request.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
    }

    /// <summary>A transaction of another worker, left open, that locks every row of the queue of the domain, so that a statement over them waits until it ends.</summary>
    public async Task<ContentTransaction> QueueLockedAsync()
    {
        var transaction = await ContentTransaction.BeginAsync(application, ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, TestContext.Current.CancellationToken);
        await using var locking = transaction.CreateCommand("SELECT count(*) FROM (SELECT 1 FROM content.sanitization_rerun_item FOR UPDATE) AS locked");
        _ = await locking.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return transaction;
    }

    /// <summary>A transaction of another worker, left open, that locks the entry of the item in the queue, so that a statement over it waits until it ends.</summary>
    public async Task<ContentTransaction> EntryLockedAsync(long item)
    {
        var transaction = await ContentTransaction.BeginAsync(application, ContentActor.Of(SystemWork.GuaranteeCheck), DomainId, TestContext.Current.CancellationToken);
        await using var locking = transaction.CreateCommand("SELECT id FROM content.sanitization_rerun_item WHERE item_id = @item FOR UPDATE");
        _ = locking.Parameters.AddWithValue("item", item);
        _ = await locking.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return transaction;
    }

    /// <summary>Waits until a session waits on a lock, failing after thirty seconds, or with the failure of the request when it ends without waiting.</summary>
    public async Task UntilSomeoneWaitsAsync(Task asked)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (!await SomeoneWaitsAsync())
        {
            if (asked.IsCompleted)
            {
                Assert.Fail($"The request ended without waiting on the lock: {asked.Exception?.GetBaseException().ToString() ?? asked.Status.ToString()}");
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, "The request never waited on the lock.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Whether a session of this database waits for a lock, as a statement held by an open transaction does; seen as the superuser, who sees what every session waits for.</summary>
    private async Task<bool> SomeoneWaitsAsync()
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_catalog.pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))! > 0;
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of this class, never input.")]
    private async Task<string> OwnerTextAsync(string statement, long item)
    {
        await using var connection = await Sql.OpenAsync(database.OwnerConnectionString);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', @domain, false)", connection))
        {
            _ = scope.Parameters.AddWithValue("domain", DomainId.ToString(CultureInfo.InvariantCulture));
            _ = await scope.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var command = new NpgsqlCommand(statement, connection);
        _ = command.Parameters.AddWithValue("item", item);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));
        return reader.GetString(0);
    }

    /// <summary>
    /// The value given sealed under the key of the row of the item and written in its column as the superuser, with the triggers of the table off for that write alone and back as
    /// they were after it: a change no path of production makes, so that one part of what the item holds changes and nothing else does.
    /// </summary>
    private async Task ReplaceAsync((string Table, string Column, string Row) at, (ProtectedColumn Sealing, string Text) value, long item)
    {
        var row = (await OwnerTextAsync($"SELECT dek_epoch || ',' || encode(dek_wrapped, 'base64') FROM {at.Table} WHERE {at.Row} = @item AND emptied_at IS NULL", item)).Split(',');
        var key = new ContentKey(int.Parse(row[0], CultureInfo.InvariantCulture), Convert.FromBase64String(row[1]));
        await database.ExecuteAsSuperuserAsync(
            $"CREATE TEMP TABLE kept AS SELECT tgname, tgenabled FROM pg_catalog.pg_trigger WHERE tgrelid = '{at.Table}'::regclass AND NOT tgisinternal; "
            + $"ALTER TABLE {at.Table} DISABLE TRIGGER USER; UPDATE {at.Table} SET {at.Column} = @value WHERE {at.Row} = @item AND emptied_at IS NULL; "
            + $"DO $f$ DECLARE t record; BEGIN FOR t IN SELECT * FROM kept LOOP EXECUTE format('ALTER TABLE {at.Table} %s TRIGGER %I', "
            + "CASE t.tgenabled WHEN 'A' THEN 'ENABLE ALWAYS' WHEN 'R' THEN 'ENABLE REPLICA' WHEN 'D' THEN 'DISABLE' ELSE 'ENABLE' END, t.tgname); END LOOP; END $f$",
            ("value", custody.Content.Reseal(value.Sealing, DomainId, key, value.Text).Envelope.ToArray()),
            ("item", item));
    }

    /// <summary>The person who annotates in the domain.</summary>
    public Task<long> AnnotatorAsync() => PersonAsync("zqx-annotator");

    /// <summary>Assigns every item the domain holds now to who annotates in it.</summary>
    public Task AssignAsync() => SeededAssignments.EveryoneAsync(database, DomainId);

    /// <summary>The person who curates the domain, and empties an item of it.</summary>
    public Task<long> CuratorAsync() => PersonAsync("zqx-curator");

    private async Task<long> PersonAsync(string name)
    {
        await using var connection = await Sql.OpenAsync(database.OwnerConnectionString);
        await using var command = new NpgsqlCommand("SELECT id FROM public.person WHERE name = @name", connection);
        _ = command.Parameters.AddWithValue("name", name);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
