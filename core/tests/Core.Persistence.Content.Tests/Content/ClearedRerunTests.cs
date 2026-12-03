using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The rerun clears the item for the version it leaves it with, in the transaction that writes it, with the access of the clearance: a text replaced, or an identical one under a new
/// version, is cleared for the new version, and a rerun of the version the item holds writes nothing and records no access.
/// </summary>
[Trait("Category", "Database")]
public sealed class ClearedRerunTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string Resanitized = "texto sanitizado de novo zqx";
    private const string Accessed = "item_cleared,content_read,-,true";

    private readonly RerunDatabase database;

    public ClearedRerunTests(RerunDatabase database)
    {
        this.database = database;
    }

    // The access of the clearance comes only with the clearance written: the write of the item records one, a rerun that writes another, and one that writes nothing none.
    [DatabaseTheory]
    [InlineData(Resanitized, false, RerunOutcome.Replaced, 2)]
    [InlineData(Sanitized, false, RerunOutcome.Identical, 2)]
    [InlineData(Sanitized, true, RerunOutcome.Identical, 1)]
    public async Task ARerunRecordsTheAccessOfTheClearanceOnlyWhenItClearsTheItem(string text, bool versionKept, RerunOutcome outcome, int accesses)
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.ItemAsync(Sanitized);
        _ = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(), RerunCase.Rerunning(text, versionKept ? ItemTexts.Version : null), TestContext.Current.CancellationToken);

        Assert.Equal((outcome, string.Join(';', Enumerable.Repeat(Accessed, accesses))), (result.Outcome, await rerun.ClearanceEventsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task ARerunOfAnItemEmptiedSinceRecordsNoAccessOfTheClearance()
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.ItemAsync(Sanitized);
        _ = await rerun.RequestAsync();
        await rerun.EmptyAsync(item);

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), RerunCase.Rerunning(Resanitized), TestContext.Current.CancellationToken);

        Assert.Equal((RerunOutcome.Refused, RerunRefusal.Emptied, Accessed), (result.Outcome, result.Refusal, await rerun.ClearanceEventsOfAsync(item)));
    }

    // As a rerun whose event meets another writer of the chain today: the item goes back to the queue with nothing of the rerun written, and the rerun does not try again by itself.
    [DatabaseFact]
    public async Task ARerunWhoseAccessOfTheClearanceLosesTheTipOfTheChainIsReturnedWithNothingWritten()
    {
        await using var own = new RerunDatabase();
        var rerun = await own.CaseAsync();
        var item = await rerun.ItemAsync(Sanitized);
        var before = await rerun.SanitizationOfAsync(item);
        _ = await rerun.RequestAsync();
        var hold = await rerun.TakenAsync();
        await rerun.ClearancesAlwaysContestedAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, RerunCase.Rerunning(Resanitized), TestContext.Current.CancellationToken);

        Assert.Equal(
            (RerunOutcome.Returned, 1L, before, ItemTexts.Version, string.Empty, Accessed),
            (result.Outcome, await rerun.ContestedClearancesAsync(), await rerun.SanitizationOfAsync(item), await rerun.ClearedForAsync(item), await rerun.RerunEventsOfAsync(item),
                await rerun.ClearanceEventsOfAsync(item)));
    }
}
