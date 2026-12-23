using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the chain takes and the commit then refuses, for another writer or for the chain being broken, is neither written nor handed over, and says which of the two it was.</summary>
[Trait("Category", "Database")]
public sealed class ChainRefusalAtTheCommitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task ResolutionIsNotRecorded(string sqlState, CustodyOutcome refusal)
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();
        await ReversalReveals.RefuseAtTheCommitAsync(ready.World.Content, "divergence_resolved", sqlState);

        var result = await ready.Divergences.ResolveAsync(new DivergenceResolution(1, ready.World.Arbiter, divergence, ResolutionMotive.Other) { ChosenReading = 1 }, Token);

        Assert.Equal((ResolutionOutcome.NotRecorded, refusal), (result.Outcome, result.Refusal?.Outcome));
        Assert.Null((await ready.StandingOfAsync(ready.Item)).Chose);
    }

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task MeasurementsAreNotHandedOver(string sqlState, CustodyOutcome refusal)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        await ReversalReveals.RefuseAtTheCommitAsync(ready.World.Content, "metrics_read", sqlState);

        var read = await ready.SeriesAsync(campaign.Id, ready.Evaluator);

        Assert.Equal((SeriesOutcome.NotRecorded, refusal, 0), (read.Outcome, read.Refusal?.Outcome, read.Measurements.Count));
    }

    [DatabaseTheory]
    [InlineData("40001")]
    [InlineData("CE002")]
    public async Task OpinionIsNotKept(string sqlState)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseAtTheCommitAsync(ready.World.Content, "opinion_issued", sqlState);

        Assert.Equal(OpinionOutcome.NotRecorded, await ready.IssueAsync(campaign));

        Assert.Empty((await ready.OpinionsAsync(ready.Evaluator)).Kept);
    }
}
