using System.Globalization;
using System.Text.Json;
using Core.Host.Campaigning;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign measured is kept with the base it was measured over, again only when enough changed, and only by who evaluates (docs/requisitos/013-concordancia-comparavel.md).</summary>
[Trait("Category", "Database")]
public sealed class MeasurementTests
{
    [DatabaseFact]
    public async Task MeasurementCarriesItsWholeBase()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        var first = await ready.ReadAsync(1, ready.World.First);
        _ = await ready.ReadAsync(1, ready.World.Second, MeasurementCase.CategoryB);
        _ = await ready.ReadAsync(1, ready.World.First, MeasurementCase.CategoryB, corrects: first);
        _ = await ready.ReadAsync(2, ready.World.First);

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var kept = Assert.Single(await ready.KeptAsync(campaign.Id));
        Assert.Equal(
            new MeasurementBase
            {
                DomainId = 1,
                CampaignId = campaign.Id,
                TaxonomyVersion = SeededAnnotations.Version,
                Unit = "comment",
                EveryReplicated = false,
                Credit = "jaccard",
                Distance = "nominal",
                Suggestion = false,
                DecimalPlaces = 6,
            },
            kept.Base);
        Assert.Equal((4, 4, 1, 0), (kept.Items, kept.Pairable, kept.LaterReadings, kept.SpanReadings));
        using var results = JsonDocument.Parse(kept.Results);
        var (all, without) = (results.RootElement.GetProperty("all").GetProperty("observed"), results.RootElement.GetProperty("without_accepted").GetProperty("observed"));
        Assert.Equal("""[{"readings":1,"items":1},{"readings":2,"items":2}]""", results.RootElement.GetProperty("people").GetRawText());
        Assert.Equal((2, 1), (all.GetProperty("base").GetProperty("items").GetInt32(), all.GetProperty("base").GetProperty("single_reading").GetInt32()));
        Assert.Equal(("0.5", "0.5"), (all.GetProperty("total").GetProperty("value").GetRawText(), without.GetProperty("total").GetProperty("value").GetRawText()));
        Assert.False(results.RootElement.GetProperty("suggestion").GetProperty("offered").GetBoolean());
        Assert.DoesNotContain("ZQX-", kept.Results, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WhoReadIsKnownInTheMeasurementOnlyByTheCodeOfTheCampaign()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var results = Assert.Single(await ready.KeptAsync(campaign.Id)).Results;
        var listed = await ready.World.Content.InDomainAsync(
            ContentActor.Person(ready.World.Curator), 1, "SELECT string_agg(label, ',') FROM content.campaign_person WHERE campaign_id = @campaign", ("campaign", campaign.Id));
        var labels = Assert.IsType<string>(listed).Split(',');
        var names = await ready.World.Content.Database.FirstColumnAsOwnerAsync("SELECT name FROM public.person");
        Assert.Equal(2, labels.Length);
        Assert.All(labels, label => Assert.Contains($"\"person\":\"{label}\"", results, StringComparison.Ordinal));
        Assert.All(names, name => Assert.DoesNotContain(name, results, StringComparison.Ordinal));
        Assert.DoesNotMatch("\"person\":\"?[0-9]+\"?[,}]", results);
    }

    [DatabaseFact]
    public async Task ReadingOfAnAcceptedSuggestionLeavesTheSecondResult()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync(suggestion: true);
        foreach (var person in new[] { ready.World.First, ready.World.Second })
        {
            var accepted = SeededAnnotations.Row(1, person, ready.Items[0]) with { Provenance = "accepted", SuggestionVersion = "ensaio-1" };
            Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, accepted)).Outcome);
        }

        await ready.AgreeAsync(1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        using var results = JsonDocument.Parse(Assert.Single(await ready.KeptAsync(campaign.Id)).Results);
        Assert.Equal((2, 1), (ItemsOf(results, "all"), ItemsOf(results, "without_accepted")));
    }

    // Each measurement counts in its transaction, after its reading and before it looks at the last one kept: the first two counts wait there for each other, so that neither sees the other
    // kept. The third count is of the one that lost, made again.
    [DatabaseFact]
    public async Task TwoMeasurementsAtOnceKeepOne()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        using var both = new Barrier(2);
        var counted = 0;
        var meeting = new Measurements(ready.World.Content.DataSource, TimeProvider.System, readings =>
        {
            if (Interlocked.Increment(ref counted) <= 2)
            {
                Assert.True(both.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "The two measurements never met.");
            }

            return CampaignReadingsMeasure.Measure(readings);
        }, ToldMeasurement.Telling);
        Task<MeasurementResult> MeasuringAsync() => Task.Run(
            () => meeting.MeasureAsync(new CampaignAct(1, ready.Evaluator), new MeasurementRequest([campaign.Id], false, MeasurementCase.Limit), TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken);

        var results = await Task.WhenAll(MeasuringAsync(), MeasuringAsync());

        Assert.Equivalent(new[] { MeasurementOutcome.Kept, MeasurementOutcome.TooCloseToTheLast }, results.Select(result => result.Outcome), strict: true);
        Assert.Equal(3, counted);
        _ = Assert.Single(await ready.KeptAsync(campaign.Id));
    }

    [DatabaseFact]
    public async Task MeasurementThatLosesTheLinkNineTimesIsKeptInTheTenth()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(ready.World.Content, "measurement_recorded", 9, "40001");

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        _ = Assert.Single(await ready.KeptAsync(campaign.Id));
        _ = Assert.Single(await ready.EventsAsync());
    }

    [DatabaseFact]
    public async Task RecomputingGivesTheSameBytes()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        _ = await ready.ReadAsync(2, ready.World.First, MeasurementCase.CategoryB);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        var before = Assert.Single(await ready.KeptAsync(campaign.Id));

        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.measurement DISABLE TRIGGER measurement_never_changes; DELETE FROM content.measurement; "
            + "ALTER TABLE content.measurement ENABLE ALWAYS TRIGGER measurement_never_changes");
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var after = Assert.Single(await ready.KeptAsync(campaign.Id));
        Assert.NotEqual(before.Id, after.Id);
        Assert.Equal((before.Results, before.BaseDigest), (after.Results, after.BaseDigest));
    }

    [DatabaseFact]
    public async Task ComparisonNamesWhatPreventsIt()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var plain = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(plain.Id));
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(plain.Id, everyReplicated: true));
        var suggested = await ready.OpenAsync(suggestion: true);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(suggested.Id));

        var (every, once) = (await ready.KeptAsync(plain.Id)) is [var last, var first] ? (last.Base, first.Base) : throw new InvalidOperationException("The campaign was not measured twice.");
        var other = Assert.Single(await ready.KeptAsync(suggested.Id)).Base;

        Assert.Equal([MeasurementPoint.Suggestion], MeasurementComparison.PreventedBy(once, other));
        Assert.Equal([MeasurementPoint.Replicated], MeasurementComparison.PreventedBy(once, every));
        Assert.Equal([MeasurementPoint.Replicated, MeasurementPoint.Suggestion], MeasurementComparison.PreventedBy(every, other));
    }

    [DatabaseFact]
    public async Task TwoCampaignsAreRefusedTogether()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var first = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        var second = await ready.OpenAsync(suggestion: true);

        var refused = await ready.Measurements.MeasureAsync(
            new CampaignAct(1, ready.Evaluator), new MeasurementRequest([first.Id, second.Id], EveryReplicated: false, MeasurementCase.Limit), TestContext.Current.CancellationToken);

        Assert.Equal(MeasurementOutcome.SeveralCampaigns, refused.Outcome);
        Assert.Empty(await ready.KeptAsync(first.Id));
        Assert.Empty(await ready.KeptAsync(second.Id));
    }

    [DatabaseFact]
    public async Task MeasurementTooCloseToTheLastIsRefused()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign.Id));
        await ready.AgreeAsync(2);
        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign.Id));
        Assert.Equal(MeasurementOutcome.TooCloseToTheLast, await ready.MeasureAsync(campaign.Id, everyReplicated: true));
        _ = Assert.Single(await ready.KeptAsync(campaign.Id));
        _ = Assert.Single(await ready.EventsAsync());

        await ready.AgreeAsync(3);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        Assert.Equal(2, (await ready.KeptAsync(campaign.Id)).Count);
    }

    [DatabaseFact]
    public async Task MeasuringIsRecordedWithTheGrant()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        var grant = await ready.GrantAsync(ready.Evaluator);

        Assert.Equal(MeasurementOutcome.NotEvaluation, await ready.MeasureAsync(campaign.Id, person: ready.World.Curator));
        Assert.Equal(MeasurementOutcome.NotEvaluation, await ready.MeasureAsync(campaign.Id, person: ready.World.First));
        Assert.Equal(MeasurementOutcome.NotFound, await ready.MeasureAsync(campaign.Id + 1));
        Assert.Empty(await ready.EventsAsync());

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var kept = Assert.Single(await ready.KeptAsync(campaign.Id));
        Assert.Equal([string.Create(CultureInfo.InvariantCulture, $"{kept.Id}|measurement_recorded|administrative_act|concessao/{grant}|{ready.Evaluator}")], await ready.EventsAsync());
    }

    private static int ItemsOf(JsonDocument results, string result) =>
        results.RootElement.GetProperty(result).GetProperty("observed").GetProperty("base").GetProperty("items").GetInt32();
}
