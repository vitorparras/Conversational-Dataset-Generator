using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Reading the measurements of a campaign (docs/requisitos/029-metrica-sem-texto.md): each reading enters the chain with who read, under which grant and of which campaign.</summary>
[Trait("Category", "Database")]
public sealed class MeasurementReadingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReadingTheMeasurementsIsRecordedWithTheGrantAndTheCampaign()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        Assert.Empty(await ready.ReadingsAsync());

        var grant = await ready.GrantAsync(ready.Evaluator);

        var read = await ready.SeriesAsync(campaign.Id, ready.Evaluator);

        Assert.Equal((SeriesOutcome.Read, 1), (read.Outcome, read.Measurements.Count));
        Assert.Equal(
            [string.Create(CultureInfo.InvariantCulture, $"domain|1|counts_read|concessao/{grant}/campanha/{campaign.Id}|{ready.Evaluator}")],
            await ready.ReadingsAsync());
    }

    [DatabaseFact]
    public async Task CampaignIsNumberedAndComesWithTheOneBefore()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var first = await ready.OpenAsync();
        var second = await ready.OpenAsync(suggestion: true);

        var (alone, after) = (await ready.SeriesAsync(first.Id, ready.Evaluator), await ready.SeriesAsync(second.Id, ready.Evaluator));

        Assert.Equal((first.Id, 1, false), (alone.Campaign!.Id, alone.Campaign.Number, alone.Campaign.Suggestion));
        Assert.Null(alone.Before);
        Assert.Equal((second.Id, 2, true, "comment"), (after.Campaign!.Id, after.Campaign.Number, after.Campaign.Suggestion, after.Campaign.Unit));
        Assert.Equal(alone.Campaign, after.Before);
    }

    [DatabaseFact]
    public async Task CategoryNobodyUsedIsKeptWithNoItem()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var diagnosis = MeasurementText.Parse(Assert.Single(await ready.KeptAsync(campaign.Id)).Results).Diagnosis;

        Assert.Equal([(MeasurementCase.CategoryA, 2), (MeasurementCase.CategoryB, 0)], diagnosis!.Categories.Select(used => (used.Category, used.Items)));
    }

    [DatabaseFact]
    public async Task ReadingIsMeasuredWithWhatItsAuthorDecidedOrWithNothing()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        foreach (var person in new[] { ready.World.First, ready.World.Second })
        {
            await RecordAsync(ready, SeededAnnotations.Row(1, person, ready.Items[0]) with { Categories = "zqx-cat-a\nzqx-cat-b", PrincipalDerived = true });
            await RecordAsync(ready, SeededAnnotations.Row(1, person, ready.Items[2]) with
            {
                Categories = null,
                Principal = null,
                PrincipalDerived = null,
                AxisValues = null,
                UndecidedReason = "contexto-insuficiente",
            });
        }

        await ready.AgreeAsync(1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var observed = MeasurementText.Parse(Assert.Single(await ready.KeptAsync(campaign.Id)).Results).All.Observed;

        // Of the two items somebody decided, one had its principal derived by the tie; the third has a reading of each person and no decision.
        Assert.Equal((2, 1, 0), (observed.Principal.Observed.Items, observed.Principal.Tied, observed.Principal.ChosenAgainstTied));
        Assert.Equal((2, 1), (observed.Base.Items, observed.Base.Undecided));
    }

    [DatabaseFact]
    public async Task ReadingOfTheWholeMaterialIsCountedApartFromTheItems()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        var (conversation, part) = await ready.World.ConversationAsync();
        _ = await ready.World.AssignAsync(part, ready.World.First);
        await RecordAsync(ready, SeededAnnotations.Row(1, ready.World.First, item: null) with { BatchId = conversation });

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var counted = MeasurementText.Parse(Assert.Single(await ready.KeptAsync(campaign.Id)).Results).All.Observed.Base;
        Assert.Equal((1, 0, 1), (counted.Items, counted.SingleReading, counted.WholeMaterial));
    }

    // As the migration 202612221800-told-counts left the ones already kept.
    [DatabaseFact]
    public async Task MeasurementKeptBeforeItSaidWhereTheCampaignWasIsRead()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        var kept = Assert.Single(await ready.KeptAsync(campaign.Id));
        Assert.NotNull(kept.Beside);

        _ = await ready.World.Content.AsSuperuserInDomainAsync(1, "ALTER TABLE content.measurement DISABLE TRIGGER USER; UPDATE content.measurement SET beside = NULL");

        Assert.Equal(kept with { Beside = null }, Assert.Single(await ready.KeptAsync(campaign.Id)));
    }

    [DatabaseFact]
    public async Task WhoDoesNotEvaluateReadsNoMeasurementAndLeavesNoReading()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var (curator, annotator) = (await ready.SeriesAsync(campaign.Id, ready.World.Curator), await ready.SeriesAsync(campaign.Id, ready.World.First));
        var missing = await ready.SeriesAsync(campaign.Id + 1, ready.Evaluator);

        Assert.Equal((SeriesOutcome.NotEvaluation, SeriesOutcome.NotEvaluation, SeriesOutcome.NotFound), (curator.Outcome, annotator.Outcome, missing.Outcome));
        Assert.Equal((0, 0, 0), (curator.Measurements.Count, annotator.Measurements.Count, missing.Measurements.Count));
        Assert.Empty(await ready.ReadingsAsync());
    }

    [DatabaseFact]
    public async Task MeasurementsAreNotHandedOverWhenTheChainRefusesTheReading()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        await ready.World.Content.BreakTheChainAsync();

        var read = await ready.SeriesAsync(campaign.Id, ready.Evaluator);

        Assert.Equal((SeriesOutcome.NotRecorded, CustodyOutcome.ChainBroken, 0), (read.Outcome, read.Refusal?.Outcome, read.Measurements.Count));
        Assert.Empty(await ready.ReadingsAsync());
    }

    [DatabaseFact]
    public async Task ReadingUnderTheGrantOfAnotherIsRefused()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();

        var refused = await new CustodyChain(ready.World.Content.DataSource).AppendAsync(
            CustodyEvent.MeasurementsRead(ready.Evaluator, 1, await ready.GrantAsync(ready.World.Curator), campaign.Id), Token);

        Assert.Equal(CustodyOutcome.WithoutGrant, refused.Outcome);
        Assert.Empty(await ready.ReadingsAsync());
    }

    private static async Task RecordAsync(MeasurementCase ready, AnnotationRow row) =>
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, row)).Outcome);
}
