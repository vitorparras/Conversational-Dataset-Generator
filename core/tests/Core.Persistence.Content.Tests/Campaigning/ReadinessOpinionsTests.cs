using System.Collections.Concurrent;
using System.Globalization;
using Core.Agreement;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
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
    /// <summary>Gives the opinion kept a digest that knows the resolutions only by their number, as an opinion that counted every one chosen as resolved has it.</summary>
    private const string DigestOfBefore =
        """
        UPDATE content.readiness_opinion o SET set_digest = (
          SELECT encode(sha256(convert_to(concat_ws(E'\n', c.id, COALESCE(EXTRACT(epoch FROM c.closed_at)::text, ''),
            COALESCE((SELECT string_agg(i.item_id || ':' || COALESCE(encode(sha256(convert_to(t.pseudonymized_text::text, 'UTF8')), 'hex'), ''), ',' ORDER BY i.item_id)
              FROM content.campaign_item i LEFT JOIN content.item_text t ON t.id = i.item_id WHERE i.campaign_id = c.id), ''),
            COALESCE((SELECT string_agg(n.id::text, ',' ORDER BY n.id) FROM content.annotation n WHERE n.campaign_id = c.id), ''),
            COALESCE((SELECT string_agg(r.id::text, ',' ORDER BY r.id) FROM content.resolution r JOIN content.divergence d ON d.id = r.divergence_id WHERE d.campaign_id = c.id), ''),
            COALESCE((SELECT max(m.id)::text FROM content.measurement m WHERE m.campaign_id = c.id), '')), 'UTF8')), 'hex')
          FROM content.campaign c WHERE c.id = o.campaign_id)
        """;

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

    // Of 26, 24 measured before the last two are read: too close while the campaign is open, and the one of the whole base once it is closed.
    [DatabaseFact]
    public async Task ClosedCampaignMeasuredAFewItemsAfterTheLastIsReady()
    {
        await using var ready = await MeasurementCase.CreateAsync(items: 26, limit: 5);
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync([.. Enumerable.Range(0, 20)]);
        await ready.DivergeAsync(20, 21, 22, 23);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.AgreeAsync(24);
        await ready.DivergeAsync(25);
        await ready.ResolveAsync(5);
        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var opinion = Readiness.Parse(Assert.Single((await ready.OpinionsAsync(ready.Evaluator)).Kept).Text);
        Assert.True(opinion.IsReady);
        Assert.Equal((21, 5), (opinion.Counts.Settled, opinion.Counts.Resolved));
        Assert.Equal([(26, null), (24, 24)], ToldMeasurement.Of(await ready.KeptAsync(campaign), limit: 5).Select(told => (told.Shown?.Total.Items, told.Shown?.Alpha.Items)));
        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign));
    }

    [DatabaseFact]
    public async Task WhatChangesAfterTheClosingNeverKeepsTheOpinionFromBeingReady()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.DivergeAsync(3);
        await ready.CloseAsync(campaign);
        async Task<(bool Measured, bool Ready)> IssuedAsync()
        {
            Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
            var opinion = Readiness.Parse((await ready.OpinionsAsync(ready.Evaluator)).Kept[^1].Text);
            return (opinion.Measured, opinion.IsReady);
        }

        Assert.Equal((false, false), await IssuedAsync());
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        Assert.Equal((true, false), await IssuedAsync());

        // Neither a resolution nor an emptying changes the readings: the measurement still holds, and only the opinion is given again.
        await ready.ResolveAsync(1);
        Assert.Equal((true, true), await IssuedAsync());
        await ready.EmptyAsync(0);
        Assert.False((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);
        Assert.Equal((true, true), await IssuedAsync());
        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign));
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

    // Each one asks whether the campaign was measured before it waits for its turn to publish: the first two meet there, so that neither sees the opinion of the other. The third time is of the one
    // that lost, made again.
    [DatabaseFact]
    public async Task TwoOpinionsAtOnceAreBothKeptAndTheSecondIsGivenOverTheFirst()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        using var both = new Barrier(2);
        var asked = 0;
        var before = new ConcurrentBag<int>();
        var meeting = new ReadinessOpinions(
            ready.World.Content.DataSource,
            TimeProvider.System,
            standing =>
            {
                before.Add(standing.Given.Count);
                return CampaignOpinion.Judge(standing);
            },
            readings =>
            {
                if (Interlocked.Increment(ref asked) <= 2)
                {
                    Assert.True(both.SignalAndWait(TimeSpan.FromSeconds(30), Token), "The two opinions never met.");
                }

                return CampaignReadingsMeasure.Measure(readings);
            },
            ToldMeasurement.Telling);
        Task<OpinionOutcome> IssuingAsync() => Task.Run(() => meeting.IssueAsync(new CampaignAct(1, ready.Evaluator), campaign, MeasurementCase.Limit, Token), Token);

        var outcomes = await Task.WhenAll(IssuingAsync(), IssuingAsync());

        Assert.Equal([OpinionOutcome.Done, OpinionOutcome.Done], outcomes);
        Assert.Equal((3, 1), (asked, before.Max()));
        Assert.Equal(2L, await ReversalReveals.CountOfStepAsync(ready.World.Content, "opinion_issued"));
        var read = await ready.OpinionsAsync(ready.Evaluator);
        Assert.Equal((2, true), (read.Kept.Count, read.IsCurrent));
    }

    [DatabaseFact]
    public async Task OpinionThatLosesTheLinkInEveryAttemptKeepsNothing()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseTheFirstInTheChainAsync(ready.World.Content, "opinion_issued", int.MaxValue, "40001");

        var outcome = await ready.IssueAsync(campaign);

        Assert.Equal(OpinionOutcome.NotRecorded, outcome);
        Assert.Equal(10L, await ready.World.Content.ScalarAsync(ReversalReveals.AttemptsInTheChain));
        Assert.Equal(0L, await ReversalReveals.CountOfStepAsync(ready.World.Content, "opinion_issued"));
        Assert.Equal(0L, await ready.World.Content.AsSuperuserInDomainAsync(1, "SELECT (SELECT count(*) FROM content.readiness_opinion) + (SELECT count(*) FROM content.published_count)"));
    }

    /// <summary>An opinion whose digest knows the resolutions only by their number is of another set only where the item whose resolution chose a reading that did not decide still counts.</summary>
    [DatabaseTheory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task OnlyTheOpinionOfACampaignWithAnUndecidedChosenIsOutdatedByTheNewCount(bool choosesTheUndecided, bool isEmptied, bool isOutdated)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        await ready.DivergeAsync(1);
        await ready.ResolveAsync(1);
        await ready.HalfDecidedAsync(2, choosesTheUndecided);
        if (isEmptied)
        {
            await ready.EmptyAsync(2);
        }

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        Assert.Equal(1, await ready.World.Content.AsSuperuserAsync("ALTER TABLE content.readiness_opinion DISABLE TRIGGER ALL; " + DigestOfBefore));

        Assert.Equal(!isOutdated, (await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);

        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        Assert.True((await ready.OpinionsAsync(ready.Evaluator)).IsCurrent);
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

    // The first campaign of the case gives every item to two people, and the second only half of them.
    [DatabaseFact]
    public async Task OnlyACampaignThatGivesEveryItemToTwoPeopleIsJudgedAsOne()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var judged = new List<bool>();
        var opinions = new ReadinessOpinions(
            ready.World.Content.DataSource,
            TimeProvider.System,
            standing =>
            {
                judged.Add(standing.EveryoneTwice);
                return CampaignOpinion.Judge(standing);
            },
            CampaignReadingsMeasure.Measure,
            ToldMeasurement.Telling);

        foreach (var everyone in new[] { true, false })
        {
            judged.Clear();
            Assert.Equal(OpinionOutcome.Done, await opinions.IssueAsync(new CampaignAct(1, ready.Evaluator), (await ready.OpenAsync()).Id, 1, Token));
            Assert.NotEmpty(judged);
            Assert.All(judged, one => Assert.Equal(everyone, one));
        }
    }

    [DatabaseFact]
    public async Task OpinionIsWeighedWithWhatTheProgressToldAndWithWhatTheAgreementTells()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        var ofTheAgreement = new CampaignScreen(new ToldCampaign(Decided: 3, Waiting: 1, Twice: 3, Items: 4));
        CampaignStanding? last = null;
        var opinions = new ReadinessOpinions(
            ready.World.Content.DataSource,
            TimeProvider.System,
            standing =>
            {
                last = standing;
                return CampaignOpinion.Judge(standing);
            },
            CampaignReadingsMeasure.Measure,
            (_, _, _, _) => [ofTheAgreement]);

        Assert.Equal(OpinionOutcome.Done, await opinions.IssueAsync(new CampaignAct(1, ready.Evaluator), campaign, MeasurementCase.Limit, Token));

        Assert.Equal([1L, 3L], last!.Others!.Select(screen => screen.At.Decided));
    }

    [DatabaseFact]
    public async Task DomainWithoutACampaignHasNoOpinion()
    {
        await using var ready = await MeasurementCase.CreateAsync();

        Assert.Equal(OpinionOutcome.NotFound, (await ready.OpinionsAsync(ready.Evaluator)).Outcome);
        Assert.Equal(OpinionOutcome.NotFound, await ready.IssueAsync(1));
    }
}
