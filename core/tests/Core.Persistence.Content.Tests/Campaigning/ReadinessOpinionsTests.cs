using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The opinion given from what the database holds of the campaign, who may ask for it and read it, and what makes it of another set.</summary>
[Trait("Category", "Database")]
public sealed class ReadinessOpinionsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OpinionOfAChangedSetIsOutdated()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        var first = await ready.ReadAsync(3, ready.World.First);
        _ = await ready.ReadAsync(3, ready.World.Second);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        Assert.True((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);

        // A correction, a measurement and an emptying change the set, each by itself.
        _ = await ready.ReadAsync(3, ready.World.First, corrects: first);
        Assert.False((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        Assert.True((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        Assert.False((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        await ready.EmptyAsync(0);
        var changed = await ready.OpinionsAsync(ready.World.Curator);

        Assert.False(changed.IsCurrent);
        Assert.Equal(3, changed.Kept.Count);
        Assert.Empty(changed.Items);
    }

    [DatabaseFact]
    public async Task ClosedCampaignReadWholeAndMeasuredIsReady()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2, 3);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var opinion = Readiness.Parse(Assert.Single((await ready.OpinionsAsync(ready.Evaluator)).Kept).Text);
        Assert.True(opinion.IsReady);
        Assert.Equal(4, opinion.Counts.Settled);
    }

    [DatabaseFact]
    public async Task OpinionThatLosesTheLinkNineTimesIsKeptInTheTenth()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseTheFirstInTheChainAsync(ready.World.Content, "opinion_issued", 9, "40001");

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        _ = Assert.Single((await ready.OpinionsAsync(ready.Evaluator)).Kept);
        _ = Assert.Single(await ready.World.Content.Database.FirstColumnAsOwnerAsync("SELECT item_id::text FROM public.custody_event WHERE step = 'opinion_issued'"));
    }

    [DatabaseFact]
    public async Task EachCheckIsReadFromTheCampaign()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        _ = await ready.ReadAsync(1, ready.World.First);
        _ = await ready.ReadAsync(1, ready.World.Second, MeasurementCase.CategoryB);
        _ = await ready.ReadAsync(2, ready.World.First);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        _ = await ready.ReadAsync(2, ready.World.Second);

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var read = await ready.OpinionsAsync(ready.World.Curator);
        var opinion = Readiness.Parse(Assert.Single(read.Kept).Text);
        Assert.Equal((false, false, false, true, false), (opinion.Closed, opinion.EveryReading, opinion.NoneOpen, opinion.EveryReason, opinion.Measured));
        Assert.Equal((2, 1, 1), (opinion.Counts.Settled, opinion.Counts.Unread, opinion.Counts.Open));
        Assert.Equal([(ready.Items[0], 2, false), (ready.Items[1], 2, true), (ready.Items[2], 2, false), (ready.Items[3], 0, false)], read.Items.Select(item => (item.Id, item.Readers, item.Diverged)));
    }

    [DatabaseFact]
    public async Task DivergenceResolvedCountsByWhetherAReadingWasChosen()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        foreach (var item in new[] { 0, 1 })
        {
            _ = await ready.ReadAsync(item, ready.World.First);
            _ = await ready.ReadAsync(item, ready.World.Second, MeasurementCase.CategoryB);
        }

        var divergences = new Divergences(ready.World.Content.DataSource, TimeProvider.System);
        var waiting = (await divergences.QueueAsync(1, ready.World.Arbiter, new DivergenceRequest(1, 50), Token)).Open;
        Assert.Equal(2, waiting.Count);
        var chosen = await divergences.ResolveAsync(new DivergenceResolution(1, ready.World.Arbiter, waiting[0].Id, ResolutionMotive.Other) { ChosenReading = 1 }, Token);
        var neither = await divergences.ResolveAsync(new DivergenceResolution(1, ready.World.Arbiter, waiting[1].Id, ResolutionMotive.NeitherFits), Token);
        Assert.Equal((ResolutionOutcome.Resolved, ResolutionOutcome.Resolved), (chosen.Outcome, neither.Outcome));

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var counts = Readiness.Parse(Assert.Single((await ready.OpinionsAsync(ready.Evaluator)).Kept).Text).Counts;
        Assert.Equal((1, 0, 2), (counts.Resolved, counts.Open, counts.Unread));
        Assert.Equal([(ReadinessItem.Neither, 1)], counts.Excluded.Select(left => (left.Key, left.Value)));
    }

    [DatabaseFact]
    public async Task OnlyTheEvaluationIssuesAndTheItemsReachOnlyTheCuration()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        Assert.Equal(OpinionOutcome.WithoutFunction, await ready.IssueAsync(campaign, ready.World.Curator));
        Assert.Equal(OpinionOutcome.WithoutFunction, await ready.IssueAsync(campaign, ready.World.First));
        Assert.Equal(OpinionOutcome.NotFound, await ready.IssueAsync(campaign + 1));
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        Assert.Equal(OpinionOutcome.WithoutFunction, (await ready.OpinionsAsync(ready.World.First)).Outcome);
        var (evaluation, curation) = (await ready.OpinionsAsync(ready.Evaluator), await ready.OpinionsAsync(ready.World.Curator));
        Assert.Equal((true, 0), (evaluation.ByTheEvaluation, evaluation.Items.Count));
        Assert.Equal((false, 4), (curation.ByTheEvaluation, curation.Items.Count));
    }

    [DatabaseFact]
    public async Task OpinionAndItsReadingEnterTheChainUnderTheGrant()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        _ = await ready.OpinionsAsync(ready.World.Curator);

        var grant = await ready.GrantAsync(ready.Evaluator);
        Assert.EndsWith(
            string.Create(CultureInfo.InvariantCulture, $"|opinion_issued|administrative_act|concessao/{grant}|{ready.Evaluator}"),
            Assert.Single(await ready.World.Content.Database.FirstColumnAsOwnerAsync(
                "SELECT concat_ws('|', item_id, step, reason, reference, actor_person_id) FROM public.custody_event WHERE item_kind = 'readiness_opinion'")),
            StringComparison.Ordinal);
        Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $"|{ready.World.Curator}"), Assert.Single(await ready.ReadingsAsync()), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DomainWithoutACampaignHasNoOpinion()
    {
        await using var ready = await MeasurementCase.CreateAsync();

        Assert.Equal(OpinionOutcome.NotFound, (await ready.OpinionsAsync(ready.Evaluator)).Outcome);
        Assert.Equal(OpinionOutcome.NotFound, await ready.IssueAsync(1));
    }
}
