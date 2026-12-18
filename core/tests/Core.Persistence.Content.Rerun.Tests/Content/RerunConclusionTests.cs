using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// How a request and an item of it end: what the request says of itself once its items concluded, the closing of a request to another version kept even when nothing is left to rerun,
/// and an end the chain refuses told as not recorded, with nothing written.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunConclusionTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado sintetico zqx";

    private readonly RerunDatabase database;

    public RerunConclusionTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The item is in the version asked for the second time and holds its map, so the second request has nothing to queue.
    [DatabaseFact]
    public async Task RequestWithNothingToRerunStillClosesTheOpenOneOfAnotherVersion()
    {
        var rerun = await database.CaseAsync();
        _ = await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)));
        var first = await rerun.RequestAsync();
        rerun.Clock.Advance(TimeSpan.FromMinutes(7));

        var second = await rerun.RequestAsync(ItemTexts.Steps);

        var closed = await rerun.ProgressAsync(first.RerunId!.Value);
        Assert.Equal((RerunOutcome.NothingToRerun, null, 1L, 0L), (second.Outcome, second.RerunId, closed.Superseded, closed.Queued));
        Assert.Equal(rerun.Clock.GetUtcNow(), Assert.NotNull(closed.LastConcludedAt), TimeSpan.FromMilliseconds(1));
    }

    [DatabaseFact]
    public async Task RequestThatTheDomainDoesNotHaveHasNoProgress()
    {
        var rerun = await database.CaseAsync();

        Assert.Null(await rerun.Queue.ProgressAsync(ContentActor.Of(SystemWork.GuaranteeCheck), rerun.DomainId, long.MaxValue, Token));
    }

    [DatabaseFact]
    public async Task RefusalAtTheLastHoldThatTheChainDoesNotTakeLeavesTheItemNotRefused()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        _ = await rerun.ItemAsync(Sanitized);
        var requested = await rerun.RequestAsync();
        for (var hold = 0; hold < SanitizationReruns.Tries; hold++)
        {
            _ = await rerun.TakenAsync();
            rerun.Clock.Advance(SanitizationReruns.Hold + TimeSpan.FromSeconds(1));
        }

        await rerun.ResanitizationsAlwaysConflictAsync();

        Assert.Null(await rerun.Queue.TakeAsync(rerun.DomainId, RerunCase.Target, Token));
        Assert.Empty((await rerun.ProgressAsync(requested.RerunId!.Value)).Refusals);
    }

    // The chain breaks after the item was read for the service, so the refusal comes from the event of the end and not from the one of the reading.
    [DatabaseFact]
    public async Task EndTheChainRefusesAfterTheItemWasReadIsNotRecordedAndWritesNothing()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        var item = await rerun.ItemAsync(Sanitized);
        _ = await rerun.RequestAsync();
        var hold = await rerun.TakenAsync();
        var before = await rerun.SanitizationOfAsync(item);

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, async (_, _) =>
        {
            await rerun.BreakChainAsync();
            return source => RerunAnswer.Of(RerunCase.Rerunning("texto sanitizado de novo zqx")(source));
        }, Token);

        Assert.Equal((RerunOutcome.NotRecorded, before, string.Empty), (result.Outcome, await rerun.SanitizationOfAsync(item), await rerun.RerunEventsOfAsync(item)));
    }
}
