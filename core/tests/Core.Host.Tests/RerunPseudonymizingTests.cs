using System.Net;
using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The rerun of a pseudonymized item (issue 102, F3): the item whose sanitized text changes is pseudonymized again in the same transaction, with the markers of its own map matched by the
/// original, its old map emptied and a new one written; an item whose text is the same keeps its pseudonymized text and its map. Items stored before the coreference get their first
/// pseudonymized text through the queue, by the groups the service gives, and never share a marker; the screen offers them even when in the version in force.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunPseudonymizingTests
{
    private const string Maps = "SELECT count(*) FILTER (WHERE emptied_at IS NULL) || ',' || count(*) FROM content.reversal_map";

    private const string MarkersOfTheItems = "SELECT item_id || ':' || marker || ':' || author FROM content.item_marker ORDER BY item_id, marker";

    /// <summary>The bytes the second item keeps of its pseudonymization: the sealed pseudonymized text and the sealed entries of its map, with the key they are under.</summary>
    private const string SecondItemBytes =
        "SELECT encode(t.pseudonymized_text, 'hex') || '|' || encode(m.entries, 'hex') || '|' || m.dek_epoch || '|' || encode(m.dek_wrapped, 'hex') FROM content.item_text t "
        + "JOIN content.reversal_map m ON m.item_id = t.id AND m.emptied_at IS NULL WHERE t.id = (SELECT max(id) FROM content.item_text)";

    /// <summary>
    /// What a rerun of the first item writes, byte for byte: its sanitization and its pseudonymized text, every map and every marker of the installation, and the events of its rerun.
    /// </summary>
    private const string WrittenForTheFirstItem =
        "SELECT concat_ws('|', encode(sanitized_text, 'hex'), encode(pseudonymized_text, 'hex'), sanitization_version, encode(sanitization_trail, 'hex'), sanitization_counts::text) "
        + "FROM content.item_text WHERE id = (SELECT min(id) FROM content.item_text) "
        + "UNION ALL (SELECT id || ':' || coalesce(emptied_at::text, '') || ':' || encode(entries, 'hex') FROM content.reversal_map ORDER BY id) "
        + "UNION ALL (SELECT item_id || ':' || marker || ':' || author FROM content.item_marker ORDER BY item_id, marker) "
        + "UNION ALL (SELECT batch_id || ':' || marker FROM content.marker_in_use ORDER BY marker) "
        + "UNION ALL SELECT count(*)::text FROM public.custody_event WHERE step = 'item_resanitized' AND item_id = (SELECT min(id) FROM content.item_text)";

    /// <summary>A database that refuses a new pseudonymized text, which the rerun writes with the new sanitized text and after the new map, so that the rerun fails in the middle.</summary>
    private const string PseudonymizedRefused =
        "CREATE FUNCTION public.zqx_pseudonymized_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN RAISE EXCEPTION 'recusa sintética'; END $f$; "
        + "CREATE TRIGGER zqx_pseudonymized_refused BEFORE UPDATE OF pseudonymized_text ON content.item_text FOR EACH ROW "
        + "WHEN (NEW.pseudonymized_text IS DISTINCT FROM OLD.pseudonymized_text) EXECUTE FUNCTION public.zqx_pseudonymized_refused()";

    /// <summary>Takes from the items of the world what the coreference gave them, as an item stored before it holds: no pseudonymized text, no map and no marker.</summary>
    private static readonly string BeforeTheCoreference = Before(null);

    /// <summary>As <see cref="BeforeTheCoreference"/>, for the first item of the world alone.</summary>
    private static readonly string FirstBeforeTheCoreference = Before("(SELECT min(id) FROM content.item_text)");

    [DatabaseFact]
    public async Task ResanitizedItemIsPseudonymizedAgainInTheSameTransaction()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        var before = await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text");
        var markers = await world.Submissions.StoredAsync(MarkersOfTheItems);
        var identical = await world.Submissions.StoredAsync(SecondItemBytes);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        var person = before[0][..15];

        // CA-2: the item whose sanitized text is the same keeps its pseudonymized text and its map byte for byte, markers included.
        Assert.Equal(identical, await world.Submissions.StoredAsync(SecondItemBytes));
        var maps = await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.Entries, "reversal_map", "WHERE emptied_at IS NULL");
        Assert.Equal((1L, 1L, 0L), (progress.Replaced, progress.Identical, progress.Refused));
        Assert.Equal([$"{person}-1 liga (00) 90000-0000 ok", $"e {person}-1 saiu"], before);
        Assert.Equal([$"{person}-1 liga [contato] ok", $"e {person}-1 saiu"], await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text"));
        Assert.Equal("2,3", Assert.Single(await world.Submissions.StoredAsync(Maps)));
        Assert.Equal(markers, await world.Submissions.StoredAsync(MarkersOfTheItems));
        Assert.Equal([true, true], [maps[0].Contains(person, StringComparison.Ordinal), maps[0].Contains("ZQX-FAKE-PERSON", StringComparison.Ordinal)]);
    }

    [DatabaseFact]
    public async Task OldItemsGetTheirFirstPseudonymizedThroughTheQueue()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(BeforeTheCoreference);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        var after = await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text");
        var (first, second) = (after[0][..15], after[1][2..17]);
        Assert.Equal((1L, 1L, 0L), (progress.Replaced, progress.Identical, progress.Refused));
        Assert.Equal([$"{first}-1 liga [contato] ok", $"e {second}-1 saiu"], after);
        Assert.Equal((true, true), (first.StartsWith("PESSOA_", StringComparison.Ordinal), first != second));
        Assert.Equal("2,2", Assert.Single(await world.Submissions.StoredAsync(Maps)));
    }

    // Every item in the version in force, one of them stored before the coreference: the screen offers the one the queue takes, and the confirmation queues it.
    [DatabaseFact]
    public async Task OldItemInTheVersionInForceIsOfferedAndQueued()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.ConcludeOneAsync();
        await world.ConcludeOneAsync();
        await world.Rerun.Submissions.Database.ExecuteAsSuperuserAsync(FirstBeforeTheCoreference);

        var page = await world.GetAsync(ScreenPaths.Rerun);
        var confirm = await world.GetAsync(ScreenPaths.RerunConfirm);
        var queued = await world.ConfirmAsync();

        Assert.DoesNotContain("Nada a reexecutar.", page.Page, StringComparison.Ordinal);
        Assert.Matches(new Regex($"href=\"{ScreenPaths.RerunConfirm}\"[^>]*>Reexecutar 1 item</a>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
        Assert.Contains("Pôr 1 item na fila", confirm.Page, StringComparison.Ordinal);
        var open = Assert.NotNull((await world.SituationAsync()).OpenRerunId);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.RerunProgressOf(open), 1L), (queued.Status, queued.Location, (await world.Rerun.ProgressAsync(open)).Queued));
    }

    // Issue 930: the new map and the new sanitized text are written before the pseudonymized one is refused, and the transaction leaves nothing of them, nor of the event and the conclusion.
    [DatabaseFact]
    public async Task PseudonymizedRefusedInTheMiddleOfTheRerunLeavesNothingOfItWritten()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.Submissions.Database.ExecuteAsSuperuserAsync(PseudonymizedRefused);
        var before = await world.Submissions.StoredAsync(WrittenForTheFirstItem);
        await world.StartAsync(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        Assert.Equal(before, await world.Submissions.StoredAsync(WrittenForTheFirstItem));
        Assert.Equal((1L, 0L, 0L), (progress.Held, progress.Replaced, progress.Refused));
        Assert.Contains(world.Log.Lines, line => line.Contains(nameof(PostgresException), StringComparison.Ordinal));
    }

    // Criterion 5 of the phase: the pseudonymized text the rerun writes is the new sanitized text, with the marker in place of the original; the phone before the name moves its offsets.
    [DatabaseFact]
    public async Task PseudonymizedOfTheRerunIsTheNewSanitizedTextSwapped()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "(00) 90000-0000 liga ZQX-FAKE-PERSON-1 ok"), ("ZQXBETO", "e saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())));

        await world.IdleAsync();

        var sanitized = (await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.SanitizedText, "item_text"))[0];
        var pseudonymized = (await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text"))[0];
        var marker = pseudonymized["[contato] liga ".Length..][..15];
        Assert.Equal(1L, (await world.ProgressAsync(rerun)).Replaced);
        Assert.Equal(("[contato] liga ZQX-FAKE-PERSON-1 ok", $"[contato] liga {marker}-1 ok"), (sanitized, pseudonymized));
        Assert.Equal(sanitized.Replace("ZQX-FAKE-PERSON", marker, StringComparison.Ordinal), pseudonymized);
        Assert.StartsWith("PESSOA_", marker, StringComparison.Ordinal);
    }

    // The swap the worker is given is the one that pseudonymizes again the item whose sanitized text changes.
    [DatabaseFact]
    public async Task WorkerPseudonymizesAgainWithTheSwapItIsGiven()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        var opened = 0;
        var swap = new PseudonymSwap(new TextBoundaries(), (elsewhere, known) =>
        {
            opened++;
            return new ConversationMarkers(new MarkerDraw(), elsewhere, known);
        });
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(InForce(), use: (swap, null));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        Assert.Equal((1L, 1L, 1), (progress.Replaced, progress.Identical, opened));
    }

    // The worker as the host builds it: the content opened with the key read and the labels the database registers, the swap of the composition, and the recognizer the host
    // registers, asked for the groups of the items stored before the coreference.
    [DatabaseFact]
    public async Task WorkerOfTheHostAsksTheRecognizerOfTheHostForTheItemsStoredBeforeTheCoreference()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            BeforeTheCoreference + $"; INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", HostKeySource.Labels.Select(label => $"('{label}')"))}");
        var recognizer = new CountingRecognizer();
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartInHostAsync(new HostKeySource(), InForce(), recognizer);

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        var after = await SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text");
        Assert.Equal((1L, 1L, 0L, 1), (progress.Replaced, progress.Identical, progress.Refused, recognizer.Asked));
        Assert.Equal([$"{after[0][..15]}-1 liga [contato] ok", $"e {after[1][2..17]}-1 saiu"], after);
        Assert.StartsWith("PESSOA_", after[0], StringComparison.Ordinal);
    }

    // A failure that is an argument of the rerun, here the answer of the service for the groups, spends a try of the item, and the item is refused when it spends them all.
    [DatabaseFact]
    public async Task AnswerThatFailsWithAnArgumentSpendsTheTriesOfTheItem()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(FirstBeforeTheCoreference);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(InForce(), use: (null, () => new CountingRecognizer(new ArgumentException("resposta sintética zqx"))));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        Assert.Equal((0L, 1L, 1L), (progress.Queued + progress.Held, progress.Identical, progress.Refused));
        Assert.Equal(RerunRefusal.Failed, Assert.Single(progress.Refusals).Refusal);
        Assert.Equal(SanitizationReruns.Tries, world.Log.Lines.Count(line => line.Contains(nameof(ArgumentException), StringComparison.Ordinal)));
    }

    // Criterion 5 of the phase, by its order (issue 952): the rerun swaps an item only after the steps in force sanitized it again, never before; the first item, whose text the phone
    // changes, is sanitized and swapped before the second is sanitized, and the second, whose text stays, is not swapped.
    [DatabaseFact]
    public async Task RerunSwapsAnItemOnlyAfterTheStepsInForceSanitizedItAgain()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        var order = new NotedOrder();
        var rerun = await world.RequestAsync(order.Steps());
        await world.StartAsync(new SanitizationRerun(new Sanitizer(order.Steps(), new TextBoundaries())), use: (order.Swap(), null));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        Assert.Equal((1L, 1L), (progress.Replaced, progress.Identical));
        Assert.Equal([NotedOrder.Sanitized, NotedOrder.Swapped, NotedOrder.Sanitized], order.Noted);
    }

    // The service is asked before the transaction of the item opens (issue 952): while it answers, no session of the database is left inside a transaction, and both connections
    // the resanitizer may take are free, which a transaction opened and whose BEGIN is deferred to its first command would not leave them; the reading before the transaction takes
    // two, the one it reads in and the one that reads the declared losses of keys.
    [DatabaseFact]
    public async Task ServiceIsAskedWithNoTransactionOfTheItemOpen()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 liga (00) 90000-0000 ok"), ("ZQXBETO", "e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(FirstBeforeTheCoreference);
        var pair = new NpgsqlConnectionStringBuilder(world.Submissions.Database.AppConnectionString) { Pooling = true, MaxPoolSize = 2, Timeout = 3 };
        await using var two = NpgsqlDataSource.Create(pair.ConnectionString);
        var recognizer = new ProbingRecognizer(world.Submissions.Database, two);
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(
            InForce(), _ => Task.FromResult(new RerunService.Access(CompositionRoot.ResanitizerOf(two, world.Submissions.Content, world.Clock), null)), (null, () => recognizer));

        await world.IdleAsync();

        var progress = await world.ProgressAsync(rerun);
        Assert.Equal((0L, true), Assert.Single(recognizer.WhenAsked));
        Assert.Equal((1L, 0L), (progress.Replaced, progress.Refused));
    }

    /// <summary>Takes from every item, or from the one the query names, what the coreference gave it, with the triggers of the content off while it does.</summary>
    private static string Before(string? item)
    {
        var (ofItem, ofText) = item is null ? ("", "") : ($" WHERE item_id = {item}", $" WHERE id = {item}");
        return "ALTER TABLE content.item_text DISABLE TRIGGER USER; ALTER TABLE content.reversal_map DISABLE TRIGGER USER; ALTER TABLE content.item_marker DISABLE TRIGGER USER; "
            + $"DELETE FROM content.item_marker{ofItem}; DELETE FROM content.reversal_map{ofItem}; UPDATE content.item_text SET pseudonymized_text = NULL{ofText}; "
            + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.reversal_map ENABLE TRIGGER USER; ALTER TABLE content.item_marker ENABLE TRIGGER USER";
    }

    private static SanitizationRerun InForce() => new(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()));

    /// <summary>The fake recognizer, counting the items it is asked for, or failing each of them with the failure given.</summary>
    private sealed class CountingRecognizer(Exception? failure = null) : IRecognizer
    {
        internal int Asked { get; private set; }

        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("Only the item is asked.");

        public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken)
        {
            Asked++;
            return failure is null ? new FakeRecognizer().RecognizeItemAsync(request, cancellationToken) : throw failure;
        }
    }

    /// <summary>
    /// The fake recognizer that, each time it is asked for an item, first counts the other sessions of the database left inside a transaction and tries to take both connections
    /// of the resanitizer, of which a transaction of the item would hold one.
    /// </summary>
    private sealed class ProbingRecognizer(ScratchDatabase database, NpgsqlDataSource resanitizing) : IRecognizer
    {
        private const string InTransaction = "SELECT count(*) FROM pg_catalog.pg_stat_activity "
            + "WHERE datname = current_database() AND pid <> pg_catalog.pg_backend_pid() AND state LIKE 'idle in transaction%'";

        internal List<(long InTransaction, bool ConnectionsFree)> WhenAsked { get; } = [];

        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("Only the item is asked.");

        public async Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken)
        {
            await using (var connection = new NpgsqlConnection(database.SuperuserConnectionString))
            {
                await connection.OpenAsync(cancellationToken);
                await using var command = new NpgsqlCommand(InTransaction, connection);
                WhenAsked.Add(((long)(await command.ExecuteScalarAsync(cancellationToken))!, await FreeAsync(cancellationToken)));
            }

            return await new FakeRecognizer().RecognizeItemAsync(request, cancellationToken);
        }

        private async Task<bool> FreeAsync(CancellationToken cancellationToken)
        {
            try
            {
                await using var first = await resanitizing.OpenConnectionAsync(cancellationToken);
                await using var second = await resanitizing.OpenConnectionAsync(cancellationToken);
                return true;
            }
            catch (NpgsqlException)
            {
                return false;
            }
        }
    }

    /// <summary>The key of the world, with the labels of the raw text and of the map of its domains, as the installation would load them.</summary>
    private sealed class HostKeySource : IMasterKeySource
    {
        internal static readonly string[] Labels = ["texto-bruto/1/v1", "texto-bruto/2/v1", "mapa-reversao/1/v1", "mapa-reversao/2/v1"];

        public string Origin => "zqx-test";

        public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken)
        {
            var key = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0x5A ^ ((index * 29) + 3))).ToArray();
            var secret = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0xA7 ^ ((index * 31) + 11))).ToArray();
            return Task.FromResult(MasterKeyReading.FromBytes(key, DerivationLabels.Of(Labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = secret }), "zqx-test"));
        }
    }
}
