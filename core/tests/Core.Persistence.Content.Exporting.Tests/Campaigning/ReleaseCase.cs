using System.Text;
using System.Text.Json.Nodes;
using Core.Export;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign taken from the database to the files, by the pieces of production, under a shift the test knows.</summary>
internal static class ReleaseCase
{
    internal const int Days = -4321;
    internal const string ExampleOfA = "ZQX_EXEMPLO_A";
    internal const string ExampleOfB = "ZQX_EXEMPLO_B";

    /// <summary>The text of every item of the case.</summary>
    internal const string Text = "pseudonimizado zqx";

    private const string Taxonomy =
        $$"""
        {"version":"ensaio-1","categories":[
          {"id":"zqx-cat-a","label":"ROTULO_A","definition":"DEFINICAO_A","includes":["{{ExampleOfA}}"],"excludes":[],"parent":null,"key":"1"},
          {"id":"zqx-cat-b","label":"ROTULO_B","definition":"DEFINICAO_B","includes":[],"excludes":["{{ExampleOfB}}"],"parent":null,"key":"2"}],
         "axes":[{"id":"zqx-eixo","label":"ROTULO_EIXO","values":[{"id":"baixo","label":"ROTULO_BAIXO"},{"id":"alto","label":"ROTULO_ALTO"}]}],
         "undecided_reasons":[{"id":"contexto-insuficiente","label":"ROTULO_1"},{"id":"fora-da-taxonomia","label":"ROTULO_2"}]}
        """;

    private static readonly ExportRequest Request = new(TestConditions.Strictest, LeavesOut: false);
    private static readonly ExportFloors Floors = new(1, 0, 100);

    internal static readonly DatasetCut Cut = new()
    {
        CoreVersion = "9.9.9",
        SanitizationVersion = "7",
        Request = Request,
        Conditions = TestConditions.Known.Names,
        Floors = Floors,
        SealWords = "PALAVRAS_DO_SELO",
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<MeasurementCase> CreateAsync()
    {
        var ready = await MeasurementCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World, Taxonomy);
        return ready;
    }

    /// <summary>A campaign of four items, two of each category, read alike by the two people, closed and with an opinion that it is ready.</summary>
    internal static async Task<long> ReadyAsync(MeasurementCase ready)
    {
        var campaign = (await ready.OpenAsync()).Id;
        await ReadAllAsync(ready);
        await JudgeAsync(ready, campaign);
        return campaign;
    }

    internal static async Task ReadAllAsync(MeasurementCase ready)
    {
        await ready.AgreeAsync(0, 1);
        foreach (var item in new[] { 2, 3 })
        {
            _ = await ready.ReadAsync(item, ready.World.First, MeasurementCase.CategoryB);
            _ = await ready.ReadAsync(item, ready.World.Second, MeasurementCase.CategoryB);
        }
    }

    internal static async Task JudgeAsync(MeasurementCase ready, long campaign)
    {
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
    }

    /// <summary>The reading of each of the items, by the two people, that the item gives no ground to decide.</summary>
    internal static async Task UndecidedAsync(MeasurementCase ready, params long[] items)
    {
        foreach (var item in items)
        {
            await UndecidedByAsync(ready, ready.World.First, item);
            await UndecidedByAsync(ready, ready.World.Second, item);
        }
    }

    internal static async Task UndecidedByAsync(MeasurementCase ready, long person, long item)
    {
        var undecided = SeededAnnotations.Row(1, person, item) with { Categories = null, Principal = null, PrincipalDerived = null, AxisValues = null, UndecidedReason = "contexto-insuficiente" };
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, undecided)).Outcome);
    }

    /// <summary>Resolves every divergence open between a reading that decided and one that did not: that of the item given by the one that did not, the others by the one that did.</summary>
    internal static async Task ChooseAsync(MeasurementCase ready, long undecided)
    {
        var divergences = new Divergences(ready.World.Content.DataSource, TimeProvider.System);
        foreach (var open in (await divergences.QueueAsync(1, ready.World.Arbiter, new DivergenceRequest(1, 50), Token)).Open)
        {
            var shown = Assert.IsType<BlindDivergence>(await divergences.ReadAsync(1, open.Id, ready.World.Arbiter, Token));
            var place = shown.Readings.Index().Single(reading => reading.Item.UndecidedReason is not null == (open.ItemId == undecided)).Index + 1;
            var resolution = new DivergenceResolution(1, ready.World.Arbiter, open.Id, ResolutionMotive.Other) { ChosenReading = place };
            Assert.Equal(ResolutionOutcome.Resolved, (await divergences.ResolveAsync(resolution, Token)).Outcome);
        }
    }

    /// <summary>Resolves every divergence open by one of its readings, but that of the item given, which is declared undecidable.</summary>
    internal static async Task ArbitrateAsync(MeasurementCase ready, long undecidable)
    {
        var divergences = new Divergences(ready.World.Content.DataSource, TimeProvider.System);
        foreach (var divergence in (await divergences.QueueAsync(1, ready.World.Arbiter, new DivergenceRequest(1, 50), Token)).Open)
        {
            var resolution = divergence.ItemId == undecidable
                ? new DivergenceResolution(1, ready.World.Arbiter, divergence.Id, ResolutionMotive.TaxonomyReason) { UndecidedReason = "contexto-insuficiente" }
                : new DivergenceResolution(1, ready.World.Arbiter, divergence.Id, ResolutionMotive.Other) { ChosenReading = 1 };
            Assert.Equal(ResolutionOutcome.Resolved, (await divergences.ResolveAsync(resolution, Token)).Outcome);
        }
    }

    /// <summary>What would leave now, as somebody approves it.</summary>
    internal static async Task<ExportSelection> SelectedAsync(MeasurementCase ready, long campaign) =>
        Select(Assert.IsType<ExportFacts>(await ExportReading.ReadAsync(ready.World.Content.DataSource, 1, campaign, Token)));

    internal static async Task<ReleaseGathering> GatherAsync(MeasurementCase ready, long campaign, ExportSelection asked, int days = Days) => await ReleaseGathering.OfAsync(
        new ExportContentReader(ready.World.Content.DataSource, ready.World.Content.Reader),
        new ReleaseAsk(1, campaign, Request, asked),
        Select,
        (gathered, selection) => ReleaseContent.Of(gathered, selection, days, "zqx-base (art. 0)"),
        Token);

    /// <summary>Every file of the set and its manifest, by name.</summary>
    internal static async Task<IReadOnlyDictionary<string, string>> FilesAsync(MeasurementCase ready, long campaign, int days = Days)
    {
        var content = Assert.IsType<DatasetContent>((await GatherAsync(ready, campaign, await SelectedAsync(ready, campaign), days)).Content);
        var files = DatasetWriter.Of(content);
        return files.Append(DatasetManifest.Of(content, files, Cut, new DatasetDelivery("zqx-marca-1", 41, "aa11")))
            .ToDictionary(file => file.Name, file => Encoding.UTF8.GetString(file.Content.Span));
    }

    internal static IReadOnlyList<JsonObject> LinesOf(IReadOnlyDictionary<string, string> files, string name) =>
        [.. files[name].Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!.AsObject())];

    internal static JsonObject ObjectOf(IReadOnlyDictionary<string, string> files, string name) => JsonNode.Parse(files[name])!.AsObject();

    /// <summary>The code of each item of the case, in its order.</summary>
    internal static async Task<IReadOnlyList<string>> CodesAsync(MeasurementCase ready)
    {
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        return [.. ready.Items.Select(item => codes[item])];
    }

    internal static ExportSelection Select(ExportFacts facts) => ExportRule.Of(ReleaseStanding.Of(facts, ShiftStanding.Kept, []), Request, TestConditions.Known.Names, Floors);
}
