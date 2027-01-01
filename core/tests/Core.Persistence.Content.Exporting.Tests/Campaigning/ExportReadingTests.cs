using System.Globalization;
using Core.Agreement;
using Core.Export;
using Core.Host.Releasing;
using Core.Ingestion.Contracts.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What would leave of a campaign as the database holds it: two comments of each category, read by two people, measured, closed and with an opinion that says it is ready.</summary>
[Trait("Category", "Database")]
public sealed class ExportReadingTests
{
    private static readonly ExportFloors Enough = new(1, 1, 5);

    // Every item of these campaigns is stricter than it.
    private static readonly ExportRequest Loosest = new(TestConditions.Loosest, LeavesOut: true);

    private static readonly ContentActor Asking = ContentActor.Of(SystemWork.Assignment);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReadyCampaignLeavesWholeByTheCodesOfItsItems()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);

        var selection = await SelectedAsync(ready, campaign);

        Assert.Empty(selection.Refusals);
        Assert.Equal((await CodesAsync(ready, 0, 1, 2, 3)).Order(StringComparer.Ordinal), selection.Items);
        Assert.Equal([new(MeasurementCase.CategoryA, 2), new(MeasurementCase.CategoryB, 2)], selection.Categories);
        Assert.Equal((SeededAnnotations.Version, TestConditions.Strictest), (selection.Version, selection.Condition));
    }

    [DatabaseFact]
    public async Task SelectionWithoutOpinionIsRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = await MeasuredAsync(ready);

        Assert.Equal(ExportRefusalKind.WithoutOpinion, Assert.Single((await SelectedAsync(ready, campaign)).Refusals).Kind);
    }

    [DatabaseFact]
    public async Task OutdatedOpinionIsRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);

        await ready.EmptyAsync(0);

        Assert.Equal(ExportRefusalKind.OutdatedOpinion, Assert.Single((await SelectedAsync(ready, campaign)).Refusals).Kind);
    }

    [DatabaseFact]
    public async Task OpinionThatSaysNotReadyIsRefusedNamingTheItemsThatWait()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1);
        await ready.DivergeAsync(2);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var refusal = Assert.Single((await SelectedAsync(ready, campaign)).Refusals);

        Assert.Equal(ExportRefusalKind.NotReady, refusal.Kind);
        Assert.Equal((await CodesAsync(ready, 2, 3)).Order(StringComparer.Ordinal), refusal.Details);
    }

    [DatabaseFact]
    public async Task OpenReportIsRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.personal_data_report DISABLE TRIGGER ALL; INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) "
            + "SELECT domain_id, item_id, 0, 3, 'code-point', id, 'name', @person FROM content.item_cleared WHERE item_id = @item",
            ("person", ready.World.First),
            ("item", ready.Items[0]));

        var refusal = Assert.Single((await SelectedAsync(ready, campaign)).Refusals);

        Assert.Equal((ExportRefusalKind.OpenReport, 1m), (refusal.Kind, refusal.Measured));
    }

    [DatabaseFact]
    public async Task TextHeldIsRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);
        _ = await ready.World.Content.AsSuperuserAsync("DELETE FROM content.item_cleared WHERE item_id = @item", ("item", ready.Items[0]));

        var refusal = Assert.Single((await SelectedAsync(ready, campaign)).Refusals);

        Assert.Equal((ExportRefusalKind.HeldText, 1m), (refusal.Kind, refusal.Measured));
    }

    [DatabaseTheory]
    [InlineData("categories = 'zqx-outra', principal = 'zqx-outra'", "zqx-outra")]
    [InlineData("axis_values = 'zqx-eixo/outro'", "zqx-eixo/outro")]
    public async Task ForeignLabelIsNamed(string written, string label)
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);
        await PlantAsync(ready, $"UPDATE content.annotation SET {written} WHERE item_id = {ready.Items[1].ToString(CultureInfo.InvariantCulture)}");

        var refusal = Assert.Single((await SelectedAsync(ready, campaign)).Refusals);

        Assert.Equal(ExportRefusalKind.ForeignLabel, refusal.Kind);
        Assert.Equal([label], refusal.Names);
        Assert.Equal(await CodesAsync(ready, 1), refusal.Details);
    }

    [DatabaseFact]
    public async Task MixedVersionsAreRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);
        await PlantAsync(ready, $"UPDATE content.annotation SET taxonomy_version = 'ensaio-0' WHERE item_id = {ready.Items[1].ToString(CultureInfo.InvariantCulture)}");

        var refusal = Assert.Single((await SelectedAsync(ready, campaign)).Refusals);

        Assert.Equal(ExportRefusalKind.MixedVersions, refusal.Kind);
        Assert.Equal(["ensaio-0", SeededAnnotations.Version], refusal.Names);
        Assert.Empty(refusal.Details);
    }

    [DatabaseFact]
    public async Task UndecidableIsLeftOutAndCounted()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        await ready.UndecidedAsync(3, ready.World.First);
        await ready.UndecidedAsync(3, ready.World.Second);
        await JudgeAsync(ready, campaign);

        var selection = await SelectedAsync(ready, campaign, new ExportFloors(3, 0, null));

        Assert.Equal([new("reason:contexto-insuficiente", 1)], selection.LeftOut);
        Assert.Equal((await CodesAsync(ready, 0, 1, 2)).Order(StringComparer.Ordinal), selection.Items);

        // Its readings leave apart, so its condition is weighed as the one of any other.
        Assert.Equal([new(ExportItem.Stricter, 4)], (await SelectedAsync(ready, campaign, request: Loosest)).LeftOut);
    }

    /// <summary>The item whose resolution chose a reading that did not decide is undecidable for the reason of that reading, and the one whose resolution chose a decision is resolved.</summary>
    [DatabaseFact]
    public async Task OpinionAndFileCountTheSameUndecided()
    {
        const string Reason = "reason:" + MeasurementCase.Undecided;
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1);
        await ready.DivergeAsync(2);
        await ResolveAsync(ready, MeasurementCase.CategoryB);
        await ready.HalfDecidedAsync(3, choosesTheUndecided: true);
        await JudgeAsync(ready, campaign);

        var counts = Readiness.Parse(Assert.Single((await ready.OpinionsAsync(ready.Evaluator)).Kept).Text).Counts;
        var selection = await SelectedAsync(ready, campaign, new ExportFloors(1, 0, null));

        Assert.Equal((2, 1), (counts.Settled, counts.Resolved));
        Assert.Equal([(Reason, 1)], counts.Excluded.Select(left => (left.Key, left.Value)));
        Assert.Empty(selection.Refusals);
        Assert.Equal([new(Reason, 1)], selection.LeftOut);
        Assert.Equal(await CodesAsync(ready, 3), selection.Undecidable);
        Assert.Equal((await CodesAsync(ready, 0, 1, 2)).Order(StringComparer.Ordinal), selection.Items);
    }

    [DatabaseFact]
    public async Task EmptiedIsLeftOutAndCountedAndItsSpansWithIt()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await SpannedAsync(ready, 0);
        await ReadAllAsync(ready);
        await JudgeAsync(ready, campaign);
        Assert.Equal(0, (await SelectedAsync(ready, campaign)).StaleSpans);

        await ready.EmptyAsync(0);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        var selection = await SelectedAsync(ready, campaign);

        Assert.Empty(selection.Refusals);
        Assert.Equal([new("emptied", 1)], selection.LeftOut);
        Assert.Equal((await CodesAsync(ready, 1, 2, 3)).Order(StringComparer.Ordinal), selection.Items);
        Assert.Equal(1, selection.StaleSpans);
        Assert.Equal([new("emptied", 1), new(ExportItem.Stricter, 3)], (await SelectedAsync(ready, campaign, request: Loosest)).LeftOut);
    }

    [DatabaseFact]
    public async Task ItemEndsWithTheReadingTheResolutionChoseAndACorrectedOneCountsForNothing()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1);
        await ready.DivergeAsync(2);
        foreach (var person in new[] { ready.World.First, ready.World.Second })
        {
            var mistaken = await ready.ReadAsync(3, person, MeasurementCase.CategoryA);
            _ = await ready.ReadAsync(3, person, MeasurementCase.CategoryB, corrects: mistaken);
        }

        var open = (await SelectionFactsAsync(ready, campaign)).Items.Single(item => item.Standing.Id == ready.Items[2]);
        await ResolveAsync(ready, MeasurementCase.CategoryB);

        var facts = await SelectionFactsAsync(ready, campaign);

        Assert.Equal([MeasurementCase.CategoryB], facts.Items.Single(item => item.Standing.Id == ready.Items[2]).Categories);
        Assert.Equal([MeasurementCase.CategoryB], facts.Items.Single(item => item.Standing.Id == ready.Items[3]).Categories);
        Assert.NotEqual(open.ReadingsDigest, facts.Items.Single(item => item.Standing.Id == ready.Items[2]).ReadingsDigest);
    }

    [DatabaseFact]
    public async Task AnyChangeChangesTheDigestAndReadingAnItemDoesNot()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        var first = await ready.ReadAsync(3, ready.World.First);
        _ = await ready.ReadAsync(3, ready.World.Second);
        await using var closed = await CreateAsync();
        var left = await ReadyAsync(closed);
        var digest = (await SelectedAsync(closed, left)).Digest;
        var before = await SelectionFactsAsync(ready, campaign);

        _ = await closed.World.Content.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.PseudonymizedText, 1, closed.Items[0]), Token);
        _ = await ready.ReadAsync(3, ready.World.First, corrects: first);
        var after = await SelectionFactsAsync(ready, campaign);

        Assert.NotNull(digest);
        Assert.Equal(digest, (await SelectedAsync(closed, left)).Digest);
        Assert.Equal([3], Enumerable.Range(0, 4).Where(at => before.Items[at].ReadingsDigest != after.Items[at].ReadingsDigest));
        Assert.Equal(before.Items.Select(item => item.TextDigest), after.Items.Select(item => item.TextDigest));

        await closed.EmptyAsync(0);
        Assert.Equal(OpinionOutcome.Done, await closed.IssueAsync(left));
        Assert.NotEqual(digest, Assert.IsType<string>((await SelectedAsync(closed, left)).Digest));
    }

    [DatabaseFact]
    public async Task CampaignTheDomainDoesNotHaveIsReadAsNone()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        Assert.Null(await ExportReading.ReadAsync(ready.World.Content.DataSource, 1, campaign + 1, Token));
        Assert.Null(await ExportReading.ReadAsync(ready.World.Content.DataSource, 2, campaign, Token));
    }

    [DatabaseFact]
    public async Task MissingShiftRefusesInsteadOfDrawing()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);
        var shifts = ready.World.Content.DateShifts;

        var before = await SelectedAsync(ready, campaign, shift: ReleaseStanding.Of(await shifts.ReadAsync(Asking, 1, Token)));
        var rows = await ready.World.Content.OwnerInDomainAsync(1, "SELECT count(*) FROM content.date_shift");
        _ = await shifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        var after = await SelectedAsync(ready, campaign, shift: ReleaseStanding.Of(await shifts.ReadAsync(Asking, 1, Token)));

        Assert.Equal((ExportRefusalKind.ShiftNotDrawn, 0L), (Assert.Single(before.Refusals).Kind, (long)rows!));
        Assert.Empty(after.Refusals);
    }

    [DatabaseFact]
    public async Task StepWithoutACaseRefusesTheRequest()
    {
        await using var ready = await CreateAsync();
        var campaign = await ReadyAsync(ready);

        var selection = await SelectedAsync(ready, campaign, steps: [SanitizationCases.All[0].Step, "zqx_nova"]);

        Assert.Equal(ExportRefusalKind.StepWithoutACase, Assert.Single(selection.Refusals).Kind);
    }

    [DatabaseFact]
    public async Task VersionWithoutItsTextRefusesTheRequest()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ReadyAsync(ready);

        var before = await SelectedAsync(ready, campaign);
        await ExportGathered.GiveTheTextAsync(ready.World);
        var after = await SelectedAsync(ready, campaign);

        var refusal = Assert.Single(before.Refusals);
        Assert.Equal(ExportRefusalKind.VersionWithoutText, refusal.Kind);
        Assert.Equal([SeededAnnotations.Version], refusal.Names);
        Assert.Empty(after.Refusals);
    }

    /// <summary>The case with the text of its version kept, which the seeding leaves out.</summary>
    private static async Task<MeasurementCase> CreateAsync()
    {
        var ready = await MeasurementCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World);
        return ready;
    }

    private static async Task<long> ReadyAsync(MeasurementCase ready)
    {
        var campaign = await MeasuredAsync(ready);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        return campaign;
    }

    private static async Task<long> MeasuredAsync(MeasurementCase ready)
    {
        var campaign = (await ready.OpenAsync()).Id;
        await ReadAllAsync(ready);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);
        return campaign;
    }

    private static async Task JudgeAsync(MeasurementCase ready, long campaign)
    {
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
    }

    /// <summary>The first two of a category and the others of the other, by the two people.</summary>
    private static async Task ReadAllAsync(MeasurementCase ready)
    {
        await ready.AgreeAsync(0, 1);
        foreach (var item in new[] { 2, 3 })
        {
            _ = await ready.ReadAsync(item, ready.World.First, MeasurementCase.CategoryB);
            _ = await ready.ReadAsync(item, ready.World.Second, MeasurementCase.CategoryB);
        }
    }

    /// <summary>Resolves the only divergence open by the reading of the category, wherever the draw shows it.</summary>
    private static async Task ResolveAsync(MeasurementCase ready, string category)
    {
        var divergences = new Divergences(ready.World.Content.DataSource, TimeProvider.System);
        var open = Assert.Single((await divergences.QueueAsync(1, ready.World.Arbiter, new DivergenceRequest(1, 50), Token)).Open);
        var shown = Assert.IsType<BlindDivergence>(await divergences.ReadAsync(1, open.Id, ready.World.Arbiter, Token));
        var place = shown.Readings.Index().Single(reading => reading.Item.Categories.Contains(category)).Index + 1;

        var resolved = await divergences.ResolveAsync(new DivergenceResolution(1, ready.World.Arbiter, open.Id, ResolutionMotive.Other) { ChosenReading = place }, Token);

        Assert.Equal(ResolutionOutcome.Resolved, resolved.Outcome);
    }

    private static async Task SpannedAsync(MeasurementCase ready, int item)
    {
        var clearance = Assert.NotNull(await new Annotations(ready.World.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike)
            .ClearanceOfAsync(ready.World.First, 1, ready.Items[item], Token));
        var row = SeededAnnotations.Row(1, ready.World.First, ready.Items[item]) with { Span = new AnnotationSpan(0, 3, clearance) };
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, row)).Outcome);
    }

    /// <summary>Changes what the readings hold, which only the superuser can with the guards of the table set aside: the database refuses it to everyone else.</summary>
    private static async Task PlantAsync(MeasurementCase ready, string change) =>
        Assert.NotEqual(0, await ready.World.Content.AsSuperuserAsync("ALTER TABLE content.annotation DISABLE TRIGGER ALL; " + change));

    private static async Task<IReadOnlyList<string>> CodesAsync(MeasurementCase ready, params int[] items)
    {
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        return [.. items.Select(item => codes[ready.Items[item]])];
    }

    private static async Task<ExportFacts> SelectionFactsAsync(MeasurementCase ready, long campaign) =>
        Assert.IsType<ExportFacts>(await ExportReading.ReadAsync(ready.World.Content.DataSource, 1, campaign, Token));

    private static async Task<ExportSelection> SelectedAsync(MeasurementCase ready, long campaign, ExportFloors? floors = null, ExportRequest? request = null, ShiftStanding shift = ShiftStanding.Kept, string[]? steps = null) => ExportRule.Of(
        ReleaseStanding.Of(await SelectionFactsAsync(ready, campaign), shift, steps ?? []), request ?? new ExportRequest(TestConditions.Strictest, LeavesOut: false), TestConditions.Known.Names, floors ?? Enough);
}
