using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Each record of the files says what the database holds, by codes: the item, the readings with their support, the arbitration, and the campaign as it was declared and drawn.</summary>
[Trait("Category", "Database")]
public sealed class ExportRecordsTests
{
    private const string Undecided = "contexto-insuficiente";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemIsToldWithItsPlaceItsFormAndItsVersions()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var said = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET position = 3, replies_to = 1, said_at = @said, author_marker = 'PESSOA_00000042', "
            + "model_version = 'zqx-modelo@1', accommodated_into = 'document', losses = 'zqx_perda' WHERE id = @item; ALTER TABLE content.item_text ENABLE TRIGGER USER",
            ("said", said),
            ("item", ready.Items[1]));

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign);
        var codes = await CodesAsync(ready);

        var plain = new GatheredItem(codes[0], "comment") { SanitizationVersion = ItemTexts.Version, Text = "pseudonimizado zqx" };
        var placed = new GatheredItem(codes[1], "document")
        {
            Position = 3,
            RepliesTo = 1,
            SaidAt = said,
            AuthorMarker = "PESSOA_00000042",
            SanitizationVersion = ItemTexts.Version,
            ModelVersion = "zqx-modelo@1",
            Text = "pseudonimizado zqx",
        };
        Assert.Equal([plain, placed], gathered.Items.Take(2));
        Assert.Equal("zqx-domain-a", gathered.Domain);
        Assert.Equal((gathered.Batches[codes[0]], gathered.Batches[codes[2]]), (gathered.Batches[codes[1]], gathered.Batches[codes[3]]));
        Assert.NotEqual(gathered.Batches[codes[0]], gathered.Batches[codes[2]]);
    }

    [DatabaseFact]
    public async Task ReadingIsToldAsItWasMade()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var (first, second) = (ready.World.First, ready.World.Second);
        await RecordAsync(ready, SeededAnnotations.Row(1, first, ready.Items[0]) with
        {
            Categories = "zqx-cat-a\nzqx-cat-b",
            PrincipalDerived = true,
            Scope = new AnnotationScope(ready.Items[0], ready.Items[1], NeighbourRead: true, ItemsRead: 2),
            Support = await SupportAsync(ready, first, 0, (7, 10), (0, 6)),
        });
        await RecordAsync(ready, SeededAnnotations.Row(1, second, ready.Items[0]) with
        {
            Categories = null,
            Principal = null,
            PrincipalDerived = null,
            AxisValues = null,
            UndecidedReason = Undecided,
        });

        var readings = (await ExportGathered.ContentAsync(ready.World, campaign)).Readings;
        var codes = await CodesAsync(ready);
        var code = codes[0];

        Assert.Equal([await ExportGathered.LabelAsync(ready.World, campaign, first), await ExportGathered.LabelAsync(ready.World, campaign, second)], readings.Select(reading => reading.Person));
        Assert.All(readings, reading => Assert.Equal((code, null), (reading.Item, reading.Batch)));
        Assert.Equal([new GatheredScope(code, codes[1], true, 2), new GatheredScope(code, code, false, 1)], readings.Select(reading => reading.Scope));
        Assert.All(readings, reading => Assert.Equal((false, true, false), (reading.IsSecondPass, reading.IsIndependent, reading.HadSuggestion)));
        var (decided, undecided) = (readings[0], readings[1]);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b"], decided.Categories);
        Assert.Equal(("zqx-cat-a", true, null, false), (decided.Principal, decided.IsPrincipalDerived, decided.UndecidedReason, decided.IsSupportedByTheWhole));
        Assert.Equal(["zqx-eixo/alto"], decided.AxisValues);
        Assert.Equal([new GatheredSupport(code, 0, 6), new GatheredSupport(code, 7, 10)], decided.Support);
        Assert.Equal((null, false, Undecided, true), (undecided.Principal, undecided.IsPrincipalDerived, undecided.UndecidedReason, undecided.IsSupportedByTheWhole));
        Assert.True(undecided is { Categories: [], AxisValues: [], Support: [] });
    }

    [DatabaseFact]
    public async Task ReadingWhoseLabelCameFromASuggestionSaysSo()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.annotation DISABLE TRIGGER USER; UPDATE content.annotation SET provenance = 'corrected', suggestion_version = 'zqx-1' WHERE author_id = @person; "
            + "ALTER TABLE content.annotation ENABLE TRIGGER USER",
            ("person", ready.World.Second));

        var readings = (await ExportGathered.ContentAsync(ready.World, campaign)).Readings;

        Assert.Equal([false, true], readings.Select(reading => reading.HadSuggestion));
    }

    [DatabaseFact]
    public async Task SupportLeftBehindByANewTextIsLeftOutAndOnlyCounted()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var person = ready.World.First;
        foreach (var item in new[] { 0, 1 })
        {
            await RecordAsync(ready, SeededAnnotations.Row(1, person, ready.Items[item]) with { Support = await SupportAsync(ready, person, item, (0, 6), (7, 10)) });
        }

        _ = await ready.World.Content.AsSuperuserAsync("UPDATE content.annotation_support SET stale_at = now() WHERE span_start = 0");
        var code = (await CodesAsync(ready))[0];

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, _ => new ExportChoice([code], []));

        Assert.Equal([new GatheredSupport(code, 7, 10)], Assert.Single(gathered.Readings).Support);
        Assert.Equal(1, gathered.StaleSupports);
    }

    [DatabaseFact]
    public async Task CorrectionAndSecondPassAreToldApartFromTheFirstReading()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync(repeatPercent: 50)).Id;
        var person = ready.World.First;
        var drawn = await ExportGathered.ReadAsync(ready.World, $"SELECT min(item_id)::text FROM content.assignment WHERE campaign_id = {campaign} AND person_id = {person} AND passage = 2");
        var returning = ready.Items.Index().Single(item => item.Item == long.Parse(drawn, CultureInfo.InvariantCulture)).Index;
        foreach (var item in Enumerable.Range(0, ready.Items.Count))
        {
            var read = await ready.ReadAsync(item, person);
            if (item == returning)
            {
                _ = await ready.ReadAsync(item, person, MeasurementCase.CategoryB, corrects: read);
            }
        }

        await CampaignCase.AgeAsync(ready.World, TimeSpan.FromDays(8));
        _ = await ready.ReadAsync(returning, person);

        var code = (await CodesAsync(ready))[returning];
        var readings = (await ExportGathered.ContentAsync(ready.World, campaign)).Readings.Where(reading => reading.Item == code);

        Assert.Equal([(false, true), (false, false), (true, false)], readings.Select(reading => (reading.IsSecondPass, reading.IsIndependent)));
    }

    [DatabaseFact]
    public async Task ReadingOfAWholeConversationGoesOnlyWithAnItemOfIt()
    {
        await using var ready = await CampaignCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World);
        var (chosen, items) = await ready.World.MaterialAsync("conversation", 2, covered: false);
        var (other, _) = await ready.World.MaterialAsync("conversation", 1, covered: false);
        var (another, _) = await ready.World.MaterialAsync("conversation", 1, covered: false);
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { Form = "conversation" })).Outcome);
        foreach (var batch in new[] { chosen, other, another })
        {
            var recorded = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.First, item: null) with { BatchId = batch });
            Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        }

        var code = (await CampaignCase.ItemCodesAsync(ready.World))[items[1]];
        var gathered = await ExportGathered.ContentAsync(ready.World, (await ready.LatestAsync()).Id, _ => new ExportChoice([code], []));

        var reading = Assert.Single(gathered.Readings);
        Assert.Equal((null, chosen, new GatheredScope(null, null, null, 1)), (reading.Item, reading.Batch, reading.Scope));
        Assert.Equal(new Dictionary<string, long> { [code] = chosen }, gathered.Batches);
        Assert.Equal(2, gathered.WholeReadingsLeftOut);
    }

    private static async Task<MeasurementCase> CreateAsync()
    {
        var ready = await MeasurementCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World);
        return ready;
    }

    private static async Task RecordAsync(MeasurementCase ready, AnnotationRow row) =>
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, row)).Outcome);

    private static async Task<string?> SupportAsync(MeasurementCase ready, long person, int item, params (int Start, int End)[] spans)
    {
        var annotations = new Annotations(ready.World.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);
        var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(person, 1, ready.Items[item], Token));
        return AnnotationSupport.LinesOf(spans.Select((span, at) => new AnnotationSupport(ready.Items[item], at + 1, span.Start, span.End, clearance)));
    }

    private static async Task<IReadOnlyList<string>> CodesAsync(MeasurementCase ready)
    {
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        return [.. ready.Items.Select(item => codes[item])];
    }
}
