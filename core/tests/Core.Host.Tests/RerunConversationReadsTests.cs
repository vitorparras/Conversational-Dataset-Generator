using Core.Host.Submissions;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;

namespace Core.Host.Tests;

/// <summary>
/// What the rerun of a conversation opens to give a name the marker it holds in another message (issue 958): each map, text and list of occurrences opens with its event of the system
/// recorded before, the maps of the other messages only in a conversation and only until every name has its pair, and two workers on one conversation end with one marker.
/// </summary>
public sealed class RerunConversationReadsTests
{
    private const string Map = "reversal_entries_read";

    /// <summary>A database that refuses a new pseudonymized text, so that the rerun fails after its reads.</summary>
    private const string PseudonymizedRefused =
        "CREATE FUNCTION public.zqx_pseudonymized_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN RAISE EXCEPTION 'recusa sintética'; END $f$; "
        + "CREATE TRIGGER zqx_pseudonymized_refused BEFORE UPDATE OF pseudonymized_text ON content.item_text FOR EACH ROW "
        + "WHEN (NEW.pseudonymized_text IS DISTINCT FROM OLD.pseudonymized_text) EXECUTE FUNCTION public.zqx_pseudonymized_refused()";

    /// <summary>The batch as a document, whose items are each a material of its own.</summary>
    private const string AsDocument =
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET declared_form = 'document'; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER";

    /// <summary>Takes from every item what the coreference gave it, as an item stored before it holds.</summary>
    private const string BeforeTheCoreference =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; ALTER TABLE content.reversal_map DISABLE TRIGGER USER; ALTER TABLE content.item_marker DISABLE TRIGGER USER; "
        + "DELETE FROM content.item_marker; DELETE FROM content.reversal_map; UPDATE content.item_text SET pseudonymized_text = NULL; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.reversal_map ENABLE TRIGGER USER; ALTER TABLE content.item_marker ENABLE TRIGGER USER";

    private static readonly (string, string)[] Joao = [("ZqxJoão", "PERSON"), ("ZqxJoao", "PERSON")];

    // Adjustment 1: the items of a document are not one conversation; each opens its own map alone and keeps a marker of its own.
    [DatabaseFact]
    public async Task ItemsOfADocumentOpenTheirOwnMapAlone()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")], Joao);
        await rerun.World.Submissions.Database.ExecuteAsSuperuserAsync(AsDocument);
        var (maps, mark) = (await rerun.MapsAsync(), await rerun.MarkAsync());
        rerun.Recognizer.Forget();

        _ = await rerun.RerunAsync();

        var after = await rerun.TextsAsync();
        Assert.NotEqual(MarkerOf(after[0]), MarkerOf(after[1]));
        Assert.Equal([$"{Map}:{maps[0]}:true", $"{Map}:{maps[1]}:true"], MapReads(await rerun.ReadsAsync(mark)));
        Assert.Equal(0, rerun.Recognizer.Calls);
    }

    // Adjustment 2: with no name new to it, each message opens its own map alone, with its event.
    [DatabaseFact]
    public async Task MessageWithNoNewNameOpensItsOwnMapAlone()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", "e ZqxJoão saiu")]);
        var (maps, mark) = (await rerun.MapsAsync(), await rerun.MarkAsync());

        var progress = await rerun.RerunAsync();

        Assert.Equal(2L, progress.Identical);
        Assert.Equal([$"{Map}:{maps[0]}:true", $"{Map}:{maps[1]}:true"], MapReads(await rerun.ReadsAsync(mark)));
    }

    // Adjustment 2: the maps of the other messages open in the order they came in, and no more once the name has its pair; the service is not asked.
    [DatabaseFact]
    public async Task MapsOpenInOrderUntilTheNameHasItsPair()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxCarla", 2)),
            [("ZQXANA", "oi"), ("ZQXBETO", "ZqxJoão chegou"), ("ZQXCAIO", "ZqxCarla falou"), ("ZQXDORA", $"{Cut} e ZqxJoão saiu")],
            Joao);
        var (before, maps, holds) = (await rerun.TextsAsync(), await rerun.MapsAsync(), await rerun.HoldAllAsync());
        var mark = await rerun.MarkAsync();
        rerun.Recognizer.Forget();

        var result = await rerun.ResanitizeAsync(holds[3]);

        Assert.Equal((RerunOutcome.Replaced, 0), (result.Outcome, rerun.Recognizer.Calls));
        Assert.Equal([$"{Map}:{maps[3]}:true", $"{Map}:{maps[0]}:true", $"{Map}:{maps[1]}:true"], MapReads(await rerun.ReadsAsync(mark)));
        Assert.Equal(MarkerOf(before[1]), MarkerOf((await rerun.TextsAsync())[3]));
    }

    // Adjustment 2: the events of the maps opened stay when the transaction of the rerun is undone, and nothing of the rerun is written.
    [DatabaseFact]
    public async Task ReadsStayWhenTheRerunIsUndone()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")], Joao);
        var (items, maps, stored) = (await rerun.ItemsAsync(), await rerun.MapsAsync(), await rerun.StoredMapsAsync());
        await rerun.World.Submissions.Database.ExecuteAsSuperuserAsync(PseudonymizedRefused);
        var (holds, mark) = (await rerun.HoldAllAsync(), await rerun.MarkAsync());

        _ = await Record.ExceptionAsync(() => rerun.ResanitizeAsync(holds[1]));

        var reads = await rerun.ReadsAsync(mark);
        Assert.Contains($"{Map}:{maps[1]}:true", reads);
        Assert.Contains($"{Map}:{maps[0]}:true", reads);
        Assert.DoesNotContain(reads, read => read.StartsWith($"item_resanitized:{items[1]}:", StringComparison.Ordinal));
        Assert.Equal(stored, await rerun.StoredMapsAsync());
    }

    // Item f8: the text, the occurrences and the map of each other message open once, each with an event of the system before the rerun; the next message of the worker opens only
    // the message whose map changed.
    [DatabaseFact]
    public async Task OtherMessagesOpenOnceWithTheirEventsBefore()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxCarla", 2), PersonOf("ZqxJoão", 1), PersonOf("ZqxJoao", 1)),
            [("ZQXANA", "ZqxCarla chegou"), ("ZQXBETO", $"{Cut} ZqxJoão saiu"), ("ZQXCAIO", $"{Cut} e ZqxJoao voltou")],
            Joao);
        var (items, maps, holds) = (await rerun.ItemsAsync(), await rerun.MapsAsync(), await rerun.HoldAllAsync());
        var first = await rerun.MarkAsync();

        _ = await rerun.ResanitizeAsync(holds[1]);
        var (second, once) = (await rerun.MarkAsync(), await rerun.ReadsAsync(first));
        _ = await rerun.ResanitizeAsync(holds[2]);

        var again = await rerun.ReadsAsync(second);
        string[] opened =
        [
            $"occurrences_read:{items[0]}:true", $"occurrences_read:{items[1]}:true", $"occurrences_read:{items[2]}:true", $"raw_text_read:{items[0]}:true",
            $"raw_text_read:{items[1]}:true", $"raw_text_read:{items[2]}:true", $"{Map}:{maps[0]}:true", $"{Map}:{maps[1]}:true", $"{Map}:{maps[2]}:true",
            $"sanitized_text_read:{items[1]}:true",
        ];
        Assert.Equal(opened.Order(StringComparer.Ordinal), once[..^1].Order(StringComparer.Ordinal));
        Assert.StartsWith($"item_resanitized:{items[1]}:", once[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(again, read => read == $"raw_text_read:{items[0]}:true" || read == $"occurrences_read:{items[0]}:true");
        Assert.Contains($"raw_text_read:{items[1]}:true", again);
        var after = await rerun.TextsAsync();
        Assert.Equal(MarkerOf(after[1]), MarkerOf(after[2]));
    }

    // Item f9: before the coreference, the raw texts of the batch open with an event each, the one of the item first, and the worker does not open them again for the next item.
    [DatabaseFact]
    public async Task RawTextsOfTheBatchOpenWithTheirEvents()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", "e ZqxJoão saiu")]);
        await rerun.World.Submissions.Database.ExecuteAsSuperuserAsync(BeforeTheCoreference);
        var (items, mark) = (await rerun.ItemsAsync(), await rerun.MarkAsync());

        _ = await rerun.RerunAsync();

        string[] raw = [$"raw_text_read:{items[0]}:true", $"raw_text_read:{items[1]}:true", $"raw_text_read:{items[1]}:true"];
        Assert.Equal(raw, (await rerun.ReadsAsync(mark)).Where(read => read.StartsWith("raw_text_read:", StringComparison.Ordinal)));
    }

    // Condition 2: two workers on the two messages of one person, with two spellings, each read before the other wrote; the serializable transaction undoes one, which comes back
    // and gets the marker of the other. The second starts when the first has prepared its answer, so that their readings of the chain, before the transaction, do not meet, and
    // both go into their transactions together. Each waits for its marker there, past the check of what it was prepared from, so that only the conflict gives one back.
    [DatabaseFact]
    public async Task TwoWorkersOnOneConversationEndWithOneMarker()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoao", 1)), [("ZQXANA", $"{Cut} ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], Joao);
        var holds = await rerun.HoldAllAsync();
        using var barrier = new Barrier(2);
        var (met, prepared) = (0, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        Task Meeting()
        {
            _ = prepared.TrySetResult();
            if (barrier.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
            {
                _ = Interlocked.Increment(ref met);
            }

            return Task.CompletedTask;
        }

        var results = await rerun.WhileNoMarkerIsWonAsync(2, async () =>
        {
            var first = Task.Run(() => rerun.ResanitizeMeanwhileAsync(holds[0], Meeting, new RerunAnswers()));
            _ = await Task.WhenAny(prepared.Task, first);
            return await Task.WhenAll(first, Task.Run(() => rerun.ResanitizeMeanwhileAsync(holds[1], Meeting, new RerunAnswers())));
        });
        await rerun.DrainAsync();

        var after = await rerun.TextsAsync();
        Assert.Equal(2, met);
        Assert.Equal([RerunOutcome.Replaced, RerunOutcome.Returned], results.Select(result => result.Outcome).Order());
        Assert.Equal(MarkerOf(after[0]), MarkerOf(after[1]));
    }

    // Item f7: a map of another message that changed after the answer was prepared, and before the transaction, gives the item back, which comes again and gets the marker of
    // the other; the serializable transaction has nothing to catch, the other being written before it began.
    [DatabaseFact]
    public async Task MapChangedBeforeTheTransactionGivesTheItemBack()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", $"{Cut} ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")], Joao);
        var holds = await rerun.HoldAllAsync();

        var result = await rerun.ResanitizeMeanwhileAsync(holds[1], async () => _ = await rerun.ResanitizeAsync(holds[0]));
        await rerun.DrainAsync();

        var after = await rerun.TextsAsync();
        Assert.Equal(RerunOutcome.Returned, result.Outcome);
        Assert.Equal(MarkerOf(after[0]), MarkerOf(after[1]));
    }

    private static string[] MapReads(IEnumerable<string> reads) => [.. reads.Where(read => read.StartsWith($"{Map}:", StringComparison.Ordinal))];
}
