using System.Globalization;
using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Ingestion;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The submission pseudonymizes every item it keeps (issue 102, F3): the group of each mention is its referent, the messages of one conversation share the marker of a group, a mention
/// the group links to an author gets the marker of the author, and each item is written with its pseudonymized text, its map and its markers, or the batch is rejected with none.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class SubmissionPseudonymizingTests
{
    private const string Rows = "SELECT count(*) FILTER (WHERE pseudonymized_text IS NOT NULL) || ',' || (SELECT count(*) FROM content.reversal_map) || ',' "
        + "|| (SELECT count(*) FROM content.item_marker) FROM content.item_text";

    private const string MarkersOfTheItems = "SELECT (dense_rank() OVER (ORDER BY item_id) - 1) || ':' || marker || ':' || author FROM content.item_marker ORDER BY item_id, marker";

    private const string ByBatch = "SELECT batch_id || ':' || count(*) FILTER (WHERE pseudonymized_text IS NOT NULL) || ',' || count(*) FROM content.item_text GROUP BY batch_id ORDER BY batch_id";

    /// <summary>A database that refuses the second item of a batch, after the first was written, so that the pseudonymization fails while it writes.</summary>
    private const string SecondItemRefused =
        "CREATE FUNCTION public.zqx_second_item_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN IF EXISTS (SELECT 1 FROM content.item_text WHERE batch_id = NEW.batch_id) THEN RAISE EXCEPTION 'recusa sintética'; END IF; RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_second_item_refused BEFORE INSERT ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.zqx_second_item_refused()";

    private static readonly int[] Granted = [SubmissionWorld.Domain];

    private static readonly OriginConditions Conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PseudonymizedTextHasTheMarkersAndNoSeededOriginal()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        var outcome = await world.SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-1 viu ZQX-FAKE-PERSON-2"), ("ZQXBETO", "e ZQX-FAKE-PERSON-2 saiu")));

        var texts = await SealedColumns.OpenedAsync(world, ContentColumns.PseudonymizedText, "item_text");
        var (first, second) = (MarkersIn(texts[0])[0], MarkersIn(texts[0])[1]);
        Assert.Equal((SubmissionKind.Done, "2,2,5"), (outcome.Kind, Assert.Single(await world.StoredAsync(Rows))));
        Assert.Equal([$"{first}-1 viu {second}-2", $"e {second}-2 saiu"], texts);
        Assert.NotEqual(first, second);
        Assert.DoesNotContain(texts, text => text.Contains("ZQX", StringComparison.Ordinal));
    }

    // Criterion 5 of the phase: what enters the pseudonymized text passed the sanitization first, and then the swap; the phone before the name moves the offsets of the name.
    [DatabaseFact]
    public async Task PseudonymizedTextIsTheSanitizedTextSwapped()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        var outcome = await world.SubmitAsync(Conversation(("ZQXANA", "(00) 90000-0000 liga ZQX-FAKE-PERSON-1 ok"), ("ZQXBETO", "e saiu")));

        var sanitized = (await SealedColumns.OpenedAsync(world, ContentColumns.SanitizedText, "item_text"))[0];
        var pseudonymized = (await SealedColumns.OpenedAsync(world, ContentColumns.PseudonymizedText, "item_text"))[0];
        var marker = Assert.Single(MarkersIn(pseudonymized));
        Assert.Equal((SubmissionKind.Done, "[contato] liga ZQX-FAKE-PERSON-1 ok"), (outcome.Kind, sanitized));
        Assert.Equal(($"[contato] liga {marker}-1 ok", pseudonymized), (sanitized.Replace("ZQX-FAKE-PERSON", marker, StringComparison.Ordinal), pseudonymized));
    }

    // Criterion 5 of the phase, by its order (issue 952): the conversation is swapped once, after the steps in force sanitized each of its texts, and nothing is sanitized after.
    [DatabaseFact]
    public async Task SwapOfTheConversationRunsAfterTheSanitizationOfEachOfItsTexts()
    {
        var order = new NotedOrder();
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer(), use: (new Sanitizer(order.Steps(), new TextBoundaries()), order.Swap()));

        var outcome = await world.SubmitAsync(Conversation(("ZQXANA", "(00) 90000-0000 liga ZQX-FAKE-PERSON-1 ok"), ("ZQXBETO", "e saiu")));

        Assert.Equal(SubmissionKind.Done, outcome.Kind);
        Assert.Equal([NotedOrder.Sanitized, NotedOrder.Sanitized, NotedOrder.Swapped], order.Noted);
    }

    [DatabaseFact]
    public async Task BatchRejectedForAnalysisLeavesNoPseudonymizedText()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var kept = (await world.SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "ZQX-FAKE-NOTHING de novo")))).Batch!.Value;
        var unavailable = new SubmissionService(
            SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: AnsweringRecognizer.Unavailable(UnavailabilityReason.ConnectionRefused)),
            world.Batches, world.DataSource, NullLogger.Instance);

        var outcome = await unavailable.SubmitAsync(SubmissionWorld.Request(), Token);
        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), Granted, outcome.Batch!.Value, Token);

        // The batch submitted before holds its rows, so the reading sees the items it looks at; the item whose analysis failed is never written, so no row of its batch holds a
        // pseudonymized text, nor the sanitized one in its place, and none of its markers is held.
        Assert.Equal(
            (BatchState.Rejected, SubmissionStoring.AnalysisUnavailable, "0"),
            (detail!.State, detail.Reason, Assert.Single(await world.StoredAsync(HeldOf(outcome.Batch.Value)))));
        Assert.Equal([$"{kept}:2,2"], await world.StoredAsync(ByBatch));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelledWhilePseudonymizingLeavesNoItemWithoutItsMap(bool afterTheItems)
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        using var cancelling = new CancellationTokenSource();

        var outcome = await CancelledBy(world, cancelling, afterTheItems).SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "ZQX-FAKE-NOTHING de novo")), cancelling.Token);
        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), Granted, outcome.Batch!.Value, Token);

        // The markers are held for the batch before the first item and stay held when it is rejected, so that no other batch is given them (0057): none when the swap was cancelled,
        // the three of the conversation (its two authors and the mention) when the cancellation came after the items.
        Assert.Equal(
            (true, BatchState.Rejected, SubmissionStoring.SubmissionCancelled, "0,0,0", afterTheItems ? "3" : "0"),
            (cancelling.IsCancellationRequested, detail!.State, detail.Reason, Assert.Single(await world.StoredAsync(Rows)), Assert.Single(await world.StoredAsync(HeldOf(outcome.Batch.Value)))));
    }

    // The conversation is swapped in one draw, so a failure of the draw is of no item and the position is left empty.
    [DatabaseTheory]
    [InlineData(nameof(InvalidOperationException), SubmissionSwapping.DrawStep, null)]
    [InlineData(nameof(ArgumentException), SubmissionSwapping.DrawStep, null)]
    [InlineData(nameof(PostgresException), SubmissionSwapping.WriteStep, 1)]
    public async Task ExceptionWhilePseudonymizingLogsBatchPositionStepAndReasonOnly(string reason, string step, int? position)
    {
        const string Processed = "ZQX-FAKE-PERSON-1 viu";
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var log = new SubmissionLog();
        var intake = SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: new FakeRecognizer());
        intake = reason switch
        {
            nameof(InvalidOperationException) => intake with { Swap = FailingWith(new InvalidOperationException($"falha sintética ao trocar {Processed}")) },
            nameof(ArgumentException) => intake with { Swap = FailingWith(new ArgumentException($"falha sintética ao trocar {Processed}")) },
            _ => intake,
        };
        if (reason == nameof(PostgresException))
        {
            await world.Database.ExecuteAsSuperuserAsync(SecondItemRefused);
        }

        var service = new SubmissionService(intake, world.Batches, world.DataSource, log);
        var request = Conversation(("ZQXANA", Processed), ("ZQXBETO", "ZQX-FAKE-NOTHING de novo"));

        // Whatever the failure of the swap, the batch is rejected as a write that failed, never left open behind an error of the server.
        var outcome = await service.SubmitAsync(request, Token);
        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), Granted, outcome.Batch!.Value, Token);
        Assert.Equal((BatchState.Rejected, SubmissionStoring.WriteFailed, "0,0,0"), (detail!.State, detail.Reason, Assert.Single(await world.StoredAsync(Rows))));

        var batch = Assert.Single(await world.StoredAsync("SELECT max(id)::text FROM content.ingestion_batch"));
        var line = Assert.Single(log.Lines, entry => entry.EventId == 352);
        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Contains($"Batch={batch} ", line.Line, StringComparison.Ordinal);
        Assert.Contains($"Step={step} ", line.Line, StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"Position={position} "), line.Line, StringComparison.Ordinal);
        Assert.Contains($"Reason={reason} ", line.Line, StringComparison.Ordinal);
        Assert.DoesNotContain(log.Lines, entry => entry.Line.Contains("ZQX", StringComparison.Ordinal) || entry.Line.Contains("sintética", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task OccurrenceOfAnotherDestinationRejectsTheBatchAsPseudonymOfRemoved()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var log = new SubmissionLog();
        var intake = SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: new FakeRecognizer()) with
        {
            Swap = FailingWith(new PseudonymOfRemovedException()),
        };

        var outcome = await new SubmissionService(intake, world.Batches, world.DataSource, log).SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-1 viu")), Token);

        // The batch is rejected for the motive of the contract, with nothing sealed, and the caller hears that the write failed.
        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), Granted, outcome.Batch!.Value, Token);
        Assert.Equal((SubmissionKind.Unavailable, SubmissionStoring.WriteFailed), (outcome.Kind, outcome.Code));
        Assert.Equal((BatchState.Rejected, "pseudonym_of_removed", "0,0,0"), (detail!.State, detail.Reason, Assert.Single(await world.StoredAsync(Rows))));
        Assert.Equal(
            "batch_closed:batch_rejected:pseudonym_of_removed",
            Assert.Single(await world.StoredAsync(
                string.Create(
                CultureInfo.InvariantCulture,
                $"SELECT step || ':' || reason || ':' || reference FROM public.custody_event WHERE item_kind = 'ingestion_batch' AND item_id = {outcome.Batch} AND step = 'batch_closed'"))));
        Assert.Contains($"Reason={nameof(PseudonymOfRemovedException)} ", Assert.Single(log.Lines, entry => entry.EventId == 352).Line, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AuthorGetsAMarkerStoredWithTheItem()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        _ = await world.SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-NOTHING"), ("ZQXBETO", "ZQX-FAKE-NOTHING"), ("ZQXANA", "ZQX-FAKE-NOTHING ok")));

        var markers = await world.StoredAsync(MarkersOfTheItems);
        var (zqa, zqb) = (MarkerOf(markers, 0), MarkerOf(markers, 1));
        var maps = await SealedColumns.OpenedAsync(world, ContentColumns.Entries, "reversal_map");
        Assert.Equal([$"0:{zqa}:true", $"1:{zqb}:true", $"2:{zqa}:true"], markers);
        Assert.NotEqual(zqa, zqb);
        static string Entry(string marker, string author) => $"{{\"marker\":\"{marker}\",\"original\":\"{author}\",\"author\":true}}";
        bool[] held = [.. maps.Zip([Entry(zqa, "ZQXANA"), Entry(zqb, "ZQXBETO"), Entry(zqa, "ZQXANA")], (map, entry) => map.Contains(entry, StringComparison.Ordinal))];
        Assert.Equal([true, true, true], held);
    }

    [DatabaseFact]
    public async Task MentionLinkedToAnAuthorGetsTheAuthorMarker()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        _ = await world.SubmitAsync(Conversation(("ZQX-FAKE-PERSON-1", "ZQX-FAKE-NOTHING"), ("ZQXBETO", "falei com ZQX-FAKE-PERSON-1")));

        var markers = await world.StoredAsync(MarkersOfTheItems);
        var (author, zqb) = (MarkerOf(markers, 0), MarkerOf(markers, 1, but: MarkerOf(markers, 0)));
        Assert.Equal($"falei com {author}-1", (await SealedColumns.OpenedAsync(world, ContentColumns.PseudonymizedText, "item_text"))[1]);
        Assert.Equal([$"0:{author}:true", .. Ordered($"1:{author}:true", $"1:{zqb}:true")], markers);
    }

    [DatabaseFact]
    public async Task NicknameOfAnAuthorGetsItsOwnMarker()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        _ = await world.SubmitAsync(Conversation(("ZQX-FAKE-PERSON-1", "ZQX-FAKE-NOTHING"), ("ZQXBETO", "falei com ZQX-FAKE-PERSON-2")));

        var texts = await SealedColumns.OpenedAsync(world, ContentColumns.PseudonymizedText, "item_text");
        var markers = await world.StoredAsync(MarkersOfTheItems);
        var (author, nickname) = (MarkerOf(markers, 0), MarkersIn(texts[1])[0]);
        Assert.Equal($"falei com {nickname}-2", texts[1]);
        Assert.NotEqual(author, nickname);
        Assert.Contains($"1:{nickname}:false", markers);
    }

    // The swap alone turns its ArgumentException into a write that failed: the same failure before the swap, in the analysis, is not caught as one, and no swap failure is told.
    [DatabaseFact]
    public async Task ArgumentExceptionBeforeTheSwapIsNotTakenForAFailureOfTheSwap()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var log = new SubmissionLog();
        var intake = SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: new ThrowingRecognizer(new ArgumentException("falha sintética ZQX")));
        var service = new SubmissionService(intake, world.Batches, world.DataSource, log);

        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-1 viu")), Token));

        Assert.DoesNotContain(log.Lines, entry => entry.EventId == 352);
    }

    [DatabaseFact]
    public async Task HomonymsInOneConversationShareTheMarker()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        _ = await world.SubmitAsync(Conversation(("ZQXANA", "ZQX-FAKE-PERSON-3 chegou"), ("ZQXBETO", "outro ZQX-FAKE-PERSON-3 saiu")));

        var texts = await SealedColumns.OpenedAsync(world, ContentColumns.PseudonymizedText, "item_text");
        var homonym = MarkersIn(texts[0])[0];
        Assert.Equal([$"{homonym}-3 chegou", $"outro {homonym}-3 saiu"], texts);
    }

    /// <summary>A recognizer that throws the failure given when it is asked for an item.</summary>
    private sealed class ThrowingRecognizer(Exception failure) : IRecognizer
    {
        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The submission asks for the whole item.");

        public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken) => throw failure;
    }

    /// <summary>A swap whose draw of the markers throws the failure given.</summary>
    private static PseudonymSwap FailingWith(Exception failure) => new(new TextBoundaries(), (_, _) => throw failure);

    /// <summary>How many markers the batch holds; the batch is a number the submission gave, never input.</summary>
    private static string HeldOf(long batch) => string.Create(CultureInfo.InvariantCulture, $"SELECT count(*)::text FROM content.marker_in_use WHERE batch_id = {batch}");

    private static SubmissionRequest Conversation(params (string Sender, string Text)[] messages) => SubmissionWorld.Request(SubmissionWorld.Messages(messages));

    /// <summary>The markers written in a text, in the order they appear.</summary>
    private static string[] MarkersIn(string text) => [.. Marker().Matches(text).Select(found => found.Value)];

    /// <summary>The marker of the item at the position given that the rows hold, the only one there but the one excluded.</summary>
    private static string MarkerOf(IEnumerable<string> rows, int item, string? but = null) =>
        Assert.Single(rows.Select(row => row.Split(':')), parts => parts[0] == item.ToString(CultureInfo.InvariantCulture) && parts[1] != but)[1];

    private static string[] Ordered(params string[] rows) => [.. rows.Order(StringComparer.Ordinal)];

    /// <summary>A service over the world that cancels the submission the first time a text is measured: by the swap, before any item, or by the marking, after all of them.</summary>
    private static SubmissionService CancelledBy(SubmissionWorld world, CancellationTokenSource cancelling, bool afterTheItems)
    {
        var rule = new ReplicationRule(minLength: 10, minSenders: 2);
        var intake = afterTheItems
            ? SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, rule, new CancellingBoundaries(cancelling), new FakeRecognizer())
            : SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: new FakeRecognizer()) with
            {
                Swap = new PseudonymSwap(new CancellingBoundaries(cancelling), (elsewhere, known) => new ConversationMarkers(new MarkerDraw(), elsewhere, known)),
            };
        return new SubmissionService(intake, world.Batches, world.DataSource, NullLogger.Instance);
    }

    [GeneratedRegex("(PESSOA|LUGAR|ORGANIZACAO)_[0-9]{8}")]
    private static partial Regex Marker();
}
