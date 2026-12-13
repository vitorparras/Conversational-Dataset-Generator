using System.Diagnostics;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The rerun opens the sanitized text of the withheld item it holds, only to compare it, by a reading of its own recorded as every reading of the sanitized text, and of no item it does
/// not hold. A rerun that fails, refuses the item, gives it back or whose reading the chain does not record leaves it withheld, and every other reading is still told it is withheld.
/// </summary>
[Trait("Category", "Database")]
public sealed class WithheldRerunTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string Resanitized = "texto sanitizado de novo zqx";
    private const string Reading = "sanitized_text_read,content_read,true";

    private readonly RerunDatabase database;

    public WithheldRerunTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TheRerunOpensTheTextOfTheWithheldItemItHoldsWithTheEventOfTheReadingAndEveryOtherReadingIsStillWithheld()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();

        var held = await rerun.Reader.ReadHeldSanitizedAsync(hold.DomainId, hold.ItemId, hold.Entry, hold.Until, rerun.Clock.GetUtcNow(), Token);
        var common = await CommonAsync(rerun, item);

        Assert.Equal((ContentReadOutcome.Read, Sanitized, item), (held.Outcome, held.Text, held.RowId));
        Assert.Equal((ContentReadOutcome.Withheld, null), (common.Outcome, common.Text));
        Assert.Equal(Reading, await rerun.SanitizedReadingsOfAsync(item));
    }

    [DatabaseFact]
    public async Task TheReadingOfTheRerunOpensNothingOfAnItemQueuedButNotHeldAndRecordsNothing()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);
        var now = rerun.Clock.GetUtcNow();

        var held = await rerun.Reader.ReadHeldSanitizedAsync(rerun.DomainId, item, await rerun.EntryOfAsync(item), now + SanitizationReruns.Hold, now, Token);

        Assert.Equal((ContentReadOutcome.NotFound, null, string.Empty), (held.Outcome, held.Text, await rerun.SanitizedReadingsOfAsync(item)));
    }

    // Another entry, another end of the hold, and the clock at the end of the hold, which the queue counts as passed.
    [DatabaseFact]
    public async Task TheReadingOfTheRerunOpensNothingOfAnItemNotUnderTheHoldGivenWhileItLastsAndRecordsNothing()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();
        var now = rerun.Clock.GetUtcNow();
        (long Entry, DateTimeOffset Until, DateTimeOffset Now)[] others = [(hold.Entry + 1, hold.Until, now), (hold.Entry, hold.Until.AddSeconds(1), now), (hold.Entry, hold.Until, hold.Until)];

        var reads = new List<ContentReadResult>();
        foreach (var (entry, until, readAt) in others)
        {
            reads.Add(await rerun.Reader.ReadHeldSanitizedAsync(hold.DomainId, hold.ItemId, entry, until, readAt, Token));
        }

        Assert.All(reads, read => Assert.Equal((ContentReadOutcome.NotFound, null), (read.Outcome, read.Text)));
        Assert.Equal(string.Empty, await rerun.SanitizedReadingsOfAsync(item));
    }

    [DatabaseFact]
    public async Task ARerunWhoseHoldTheClockPassedOpensNothingOfTheTextRecordsNoReadingOfItAndLeavesTheItemWithheld()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();
        rerun.Clock.Advance(SanitizationReruns.Hold + TimeSpan.FromSeconds(1));
        var prepared = false;

        Resanitized Prepared(RerunSource source)
        {
            prepared = true;
            return RerunCase.Rerunning(Resanitized)(source);
        }

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, Prepared, Token);

        Assert.Equal((false, string.Empty), (prepared, await rerun.SanitizedReadingsOfAsync(item)));
        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.Returned, result.Outcome));
    }

    [DatabaseFact]
    public async Task ARerunThatFailsLeavesTheItemWithheld()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);

        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(), (_, _) => Task.FromResult<Func<RerunSource, RerunAnswer>>(_ => RerunAnswer.Unanswered), Token);

        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.Failed, result.Outcome));
    }

    [DatabaseFact]
    public async Task ARerunThatRefusesTheItemLeavesItWithheld()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);

        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(), (_, _) => Task.FromResult<Func<RerunSource, RerunAnswer>>(_ => new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair)), Token);

        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.Refused, result.Outcome));
    }

    [DatabaseFact]
    public async Task ARerunThatGivesTheItemBackLeavesItWithheld()
    {
        var rerun = await database.CaseAsync();
        var item = await WithheldAsync(rerun);
        var replaced = RerunCase.Rerunning(Resanitized);

        Resanitized AfterAnotherWriter(RerunSource source)
        {
            rerun.AppendElsewhere();
            return replaced(source);
        }

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), AfterAnotherWriter, Token);

        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.Returned, result.Outcome));
    }

    // The chain refuses every event once broken, so the class database would be of no use to the next test.
    [DatabaseFact]
    public async Task ARerunWhoseReadingTheChainDoesNotRecordLeavesTheItemWithheld()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();
        await rerun.BreakChainAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, RerunCase.Rerunning(Resanitized), Token);

        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.NotRecorded, result.Outcome));
    }

    // Only the reading of the held text fails, refused by the chain as a conflict at every try; the trigger stays, so the class database would be of no use to the next test.
    [DatabaseFact]
    public async Task ARerunWhoseReadingOfTheHeldTextTheChainDoesNotRecordPreparesNothingAndLeavesTheItemWithheld()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();
        await rerun.SanitizedReadingsAlwaysConflictAsync();
        var prepared = false;

        Resanitized Prepared(RerunSource source)
        {
            prepared = true;
            return RerunCase.Rerunning(Resanitized)(source);
        }

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, Prepared, Token);

        Assert.Equal((false, string.Empty), (prepared, await rerun.SanitizedReadingsOfAsync(item)));
        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.NotRecorded, result.Outcome));
    }

    // The reading of the raw text waits two seconds in the database, and the clock of the rerun starts one second before the end of the hold and runs as the real one: the hold ends after
    // the raw text opened and before the held text is read. The waiting stays, so the class database would be of no use to the next test.
    [DatabaseFact]
    public async Task ARerunWhoseHoldEndsAfterTheRawTextOpenedOpensNothingOfTheHeldTextAndLeavesTheItemWithheld()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        var item = await WithheldAsync(rerun);
        var hold = await rerun.TakenAsync();
        await rerun.RawReadingsWaitTwoSecondsAsync();
        var prepared = false;

        Resanitized Prepared(RerunSource source)
        {
            prepared = true;
            return RerunCase.Rerunning(Resanitized)(source);
        }

        var result = await rerun.ResanitizerTimedBy(new RunningFrom(hold.Until.AddSeconds(-1))).ResanitizeAsync(hold, Prepared, Token);

        Assert.Equal(("raw_text_read,content_read,true", false, string.Empty), (await rerun.RawReadingsOfAsync(item), prepared, await rerun.SanitizedReadingsOfAsync(item)));
        await AssertWithheldAfterAsync(rerun, item, (RerunOutcome.Returned, result.Outcome));
    }

    /// <summary>An item of the accepted batch whose clearance a write took away, queued by a request to the target and shown withheld.</summary>
    private static async Task<long> WithheldAsync(RerunCase rerun)
    {
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, await rerun.ClearanceTriggersAsync());
        var item = await rerun.ItemAsync(Sanitized);
        await rerun.WithholdAsync(item);
        _ = await rerun.RequestAsync();
        Assert.Equal(string.Empty, await rerun.ClearedForAsync(item));
        return item;
    }

    private static Task<ContentReadResult> CommonAsync(RerunCase rerun, long item) =>
        rerun.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.SanitizationRerun), ContentColumns.SanitizedText, rerun.DomainId, item), Token);

    /// <summary>The rerun ended as expected, the item is cleared for no version, and the common reading of its sanitized text is told it is withheld.</summary>
    private static async Task AssertWithheldAfterAsync(RerunCase rerun, long item, (RerunOutcome Expected, RerunOutcome Actual) outcome) =>
        Assert.Equal((outcome.Expected, string.Empty, ContentReadOutcome.Withheld), (outcome.Actual, await rerun.ClearedForAsync(item), (await CommonAsync(rerun, item)).Outcome));

    /// <summary>A clock that starts at the instant given and then runs as the real one, for the end of a hold to pass while the database waits.</summary>
    private sealed class RunningFrom(DateTimeOffset start) : TimeProvider
    {
        private readonly Stopwatch running = Stopwatch.StartNew();

        public override DateTimeOffset GetUtcNow() => start + running.Elapsed;
    }
}
