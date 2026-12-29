using System.Text;
using System.Text.Json.Nodes;
using Core.Export;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Exporting;
using Core.Platform.Keys;
using Core.Platform.Versions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Releasing;

/// <summary>What was gathered reaches the writer whole, and a comment tells nothing of what it came in with.</summary>
public sealed class ReleaseContentTests
{
    private const long Material = 7310000011;

    private static readonly GatheredItem Item = new("ZQX1", "conversation")
    {
        Position = 3,
        RepliesTo = 2,
        SaidAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
        AuthorMarker = "PESSOA_1",
        RepeatedContent = 920077,
        SanitizationVersion = "7",
        ModelVersion = "zqx-modelo@1",
        Text = "TEXTO_1",
    };

    private static readonly GatheredReading Reading = new("ZQX1", null, "ZQA-222")
    {
        IsSecondPass = true,
        IsIndependent = true,
        HadSuggestion = true,
        Categories = ["zqx-cat-a"],
        Principal = "zqx-cat-a",
        IsPrincipalDerived = true,
        AxisValues = ["zqx-eixo/alto"],
        UndecidedReason = "zqx-motivo",
        Support = [new("ZQX1", 4, 9)],
        IsSupportedByTheWhole = true,
        Scope = new("ZQX1", "ZQX2", true, 5),
    };

    private static readonly GatheredCampaign Campaign = new()
    {
        Form = "conversation",
        PairPercent = 11,
        RepeatPercent = 12,
        RepeatDays = 13,
        FloorPercent = 14,
        CountsCategories = true,
        CountsPrincipal = true,
        CountsAxes = true,
        BoundaryTolerance = 15,
        Credit = "zqx-credito",
        Distance = "zqx-distancia",
        Arbitration = "zqx-arbitragem",
        HasSuggestion = true,
        Stop = "zqx-parada",
        Seed = "aa11",
        IsDrawnByCode = true,
        Taxonomy = """{"version":"ensaio-1","categories":[{"id":"zqx-cat-a","includes":[],"excludes":[]}],"axes":[{"id":"zqx-eixo","values":[{"id":"alto"}]}]}""",
        LaterSeeds = ["bb22"],
        People = [new("ZQA-222", true)],
        Drawn = [new("ZQX1", ["ZQA-222"], true)],
        Withheld = ["zqx-cat-a"],
    };

    private static readonly ExportSelection Selection = new() { Version = "ensaio-1", Items = ["ZQX1"], Digest = "cc33" };

    [Fact]
    public void EveryGatheredFieldReachesTheContent()
    {
        var content = ReleaseContent.Of(Gathered([Item], [Reading]), Selection, -4321, "zqx-base");

        Assert.Equivalent(
            new
            {
                Domain = "zqx-dominio-1",
                Selection,
                Items = new[] { ItemThere },
                Readings = new[] { ReadingThere },
                Resolutions = new[] { new DatasetResolution("ZQX1", "ZQA-222", "other", "zqx-motivo") },
                Campaign = CampaignThere,
                Taxonomy = new DatasetTaxonomy(Campaign.Taxonomy, ["zqx-cat-a"]),
                StaleSupports = 6,
                WholeReadingsLeftOut = 8,
                LegalBasis = "zqx-base",
                ShiftDays = -4321,
            },
            content,
            strict: true);
    }

    [Fact]
    public void CommentTellsNeitherAConversationNorItsPlace()
    {
        var content = ReleaseContent.Of(Gathered([Item with { Form = "comment" }], []), Selection, 0, "zqx-base");

        var comment = Assert.Single(content.Items);
        Assert.Equal((null, null, null, null), (comment.Conversation, comment.Position, comment.RepliesTo, comment.SaidAt));
    }

    [Fact]
    public void DocumentKeepsItsPlaceAndTellsNoMoment()
    {
        var content = ReleaseContent.Of(Gathered([Item with { Form = "document" }], []), Selection, 0, "zqx-base");

        var document = Assert.Single(content.Items);
        Assert.NotNull(Item.SaidAt);
        Assert.Equal((Item.Position, null), (document.Position, document.SaidAt));
    }

    [Fact]
    public void DocumentInPartsKeepsTheReadingsOfTheWhole()
    {
        var files = DatasetWriter.Of(InParts("TEXTO_1"));

        Assert.Equal(["ZQX1", "ZQX1"], LinesOf(files, "itens.jsonl").Select(line => (string?)line["conversa"]));
        var line = Assert.Single(LinesOf(files, "anotacoes.jsonl"));
        Assert.Equal(("conversa", "ZQX1"), ((string?)line["alvo"], (string?)line["codigo"]));
    }

    [Fact]
    public void CutTellsWhatTheInstallationDeclares()
    {
        using var source = NpgsqlDataSource.Create("Host=zqx-nenhum");
        var request = new ExportRequest("restrita", LeavesOut: true);
        var terms = new ReleaseTerms(["restrita", "aberta"], domain => new ExportFloors(domain.Length, 5, 60), "zqx-base", "9.9.9", "zqx-selo");
        var steps = new SanitizationSteps([new ConversationRerun.ForgetStep("zqx_etapa", [])]);

        var cut = SelectionsOver(source, terms, steps).CutOf("zqx-dominio-1", request);

        var expected = new DatasetCut
        {
            CoreVersion = "9.9.9",
            SanitizationVersion = steps.Version,
            Request = request,
            Conditions = terms.Conditions,
            Floors = new ExportFloors("zqx-dominio-1".Length, 5, 60),
            SealWords = "zqx-selo",
        };
        Assert.Equal(expected, cut);
    }

    [Fact]
    public void RootGivesTheSelectionsTheStepsOfTheSanitizerAndTheWordsOfTheSeal()
    {
        using var source = NpgsqlDataSource.Create("Host=zqx-nenhum");
        using var startup = new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(new LabelledKeySource("zqx-rotulo")).BuildServiceProvider();
        var services = new ServiceCollection().AddSingleton(startup)
            .AddSingleton(new VersionReport(new BuildInfo(VersionValue.Present("9.9.9"), VersionValue.Present("aec931b7"), WorkingTree.Clean)));
        CompositionRoot.AddReleasing(services, new Dictionary<string, string>
        {
            [AdmissionConfiguration.ConditionsPath] = "restrita",
            [SealConfiguration.SituationPath] = nameof(SealSituation.Manual)
        });
        using var provider = services.BuildServiceProvider();

        var cut = provider.GetRequiredService<ReleaseSelections>().CutOf("zqx-dominio-1", new ExportRequest("restrita", LeavesOut: false));

        Assert.Equal((CompositionRoot.StepsOf().Version, SealProtection.InTheManifest(SealSituation.Manual)), (cut.SanitizationVersion, cut.SealWords));
    }

    [Fact]
    public void SelectionsWithoutAStepAreRefused()
    {
        using var source = NpgsqlDataSource.Create("Host=zqx-nenhum");
        var terms = new ReleaseTerms(["restrita"], _ => new ExportFloors(1, 0, 100), "zqx-base", "9.9.9", "zqx-selo");

        Assert.Equal("steps", Assert.Throws<ArgumentException>(() => SelectionsOver(source, terms, new SanitizationSteps([]))).ParamName);
    }

    private static ReleaseSelections SelectionsOver(NpgsqlDataSource source, ReleaseTerms terms, SanitizationSteps steps) =>
        new(source, new DomainShifts(source, new LabelledKeySource("zqx-rotulo")), terms, steps);

    /// <summary>A document of two parts read whole, which the writer takes, with the text given in the first.</summary>
    internal static DatasetContent InParts(string text)
    {
        GatheredItem[] parts = [Item with { Form = "document", Text = text }, Item with { Code = "ZQX2", Form = "document", Position = 4, RepeatedContent = null }];
        var whole = Reading with { Item = null, Batch = Material, IsSecondPass = false, UndecidedReason = null, Support = [], Scope = new(null, null, null, 2) };
        var gathered = Gathered(parts, [whole]);
        var once = gathered with { Campaign = gathered.Campaign with { RepeatPercent = 0 } };
        return ReleaseContent.Of(once, Selection with { Items = ["ZQX1", "ZQX2"] }, 0, "zqx-base");
    }

    private static object ItemThere => new
    {
        Item.Code,
        Conversation = Material,
        Item.Position,
        Item.RepliesTo,
        Item.SaidAt,
        Item.AuthorMarker,
        Item.Form,
        Item.Text,
        Item.RepeatedContent,
        Item.SanitizationVersion,
        Item.ModelVersion,
    };

    private static object ReadingThere => new
    {
        Reading.Item,
        Conversation = (long?)null,
        Reading.Person,
        Reading.IsSecondPass,
        Reading.IsIndependent,
        Reading.HadSuggestion,
        Reading.Categories,
        Reading.Principal,
        Reading.IsPrincipalDerived,
        Reading.AxisValues,
        Reading.UndecidedReason,
        Support = new[] { new DatasetSupport("ZQX1", 4, 9) },
        Reading.IsSupportedByTheWhole,
        Scope = new DatasetScope("ZQX1", "ZQX2", true, 5),
    };

    private static object CampaignThere => new
    {
        Rules = new
        {
            Campaign.Form,
            Campaign.PairPercent,
            Campaign.RepeatPercent,
            Campaign.RepeatDays,
            Campaign.FloorPercent,
            Campaign.CountsCategories,
            Campaign.CountsPrincipal,
            Campaign.CountsAxes,
            Campaign.BoundaryTolerance,
            Campaign.Credit,
            Campaign.Distance,
            Campaign.Arbitration,
            Campaign.HasSuggestion,
            Campaign.Stop,
        },
        Campaign.Seed,
        Campaign.LaterSeeds,
        Campaign.IsDrawnByCode,
        People = new[] { new DatasetPerson("ZQA-222", true) },
        Drawn = new[] { new DatasetDrawnItem("ZQX1", ["ZQA-222"], true) },
    };

    private static GatheredContent Gathered(IReadOnlyList<GatheredItem> items, IReadOnlyList<GatheredReading> readings) => new()
    {
        Domain = "zqx-dominio-1",
        Items = items,
        Readings = readings,
        Resolutions = [new("ZQX1", "ZQA-222", "other", "zqx-motivo")],
        Campaign = Campaign with { Drawn = [.. items.Select(item => new GatheredDrawnItem(item.Code, ["ZQA-222"], true))] },
        Batches = items.ToDictionary(item => item.Code, _ => Material),
        StaleSupports = 6,
        WholeReadingsLeftOut = 8,
    };

    private static IReadOnlyList<JsonObject> LinesOf(IReadOnlyList<DatasetFile> files, string name) =>
        [.. Encoding.UTF8.GetString(files.Single(file => file.Name == name).Content.Span).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!.AsObject())];
}
