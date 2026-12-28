using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Export.Writing;

namespace Core.Export.Tests.Writing;

/// <summary>
/// Two conversations gathered in the order they came in, which is the reverse of the one of their codes: three messages leave, one could not be decided, one lost its text and one is stricter
/// than the contract. The numbers are of the kind the base gives, and no file may have them.
/// </summary>
internal static class DatasetCase
{
    internal const string PersonA = "ZQA-222";
    internal const string PersonB = "ZQB-333";
    internal const string Undecidable = "ZQX7";
    internal const string Emptied = "ZQX6";
    internal const string Stricter = "ZQX5";
    internal const long FirstConversation = 910011;
    internal const long SecondConversation = 910012;
    internal const long SharedContent = 920077;
    internal const int Days = -4321;

    /// <summary>The model the service runs, by its real name: the dots of its version are what the audit reads.</summary>
    internal const string Model = "pt_core_news_md@3.8.0";

    internal static readonly DateTimeOffset Start = new(2031, 3, 4, 8, 0, 0, TimeSpan.Zero);

    internal static readonly DatasetReading Reading = new() { Item = "ZQX9", Person = PersonA, Categories = ["zqx-cat-b", "zqx-cat-a"], Principal = "zqx-cat-b", IsPrincipalDerived = false, AxisValues = ["zqx-eixo/alto"] };

    internal static readonly DatasetContent Content = new()
    {
        Domain = "zqx-dominio",
        Selection = new ExportSelection
        {
            Version = "ensaio-1",
            Items = ["ZQX2", "ZQX8", "ZQX9"],
            Undecidable = [Undecidable],
            LeftOut = [new(ExportItem.Emptied, 1), new("reason:zqx-motivo", 1), new(ExportItem.Stricter, 1)],
            Categories = [new("zqx-cat-a", 2), new("zqx-cat-b", 2)],
            Ratio = 1m,
            Condition = "zqx_media",
        },
        Items =
        [
            Item("ZQX9", FirstConversation, 1) with { SaidAt = Start, RepeatedContent = SharedContent },
            Item("ZQX8", FirstConversation, 2) with { SaidAt = Start.AddSeconds(90), RepliesTo = 1 },
            Item("ZQX2", SecondConversation, 1) with { SaidAt = Start.AddDays(2), RepeatedContent = SharedContent, ModelVersion = null },
        ],
        Readings =
        [
            Reading,
            Reading with { Person = PersonB, Categories = ["zqx-cat-a"], Principal = "zqx-cat-a", AxisValues = [] },
            new() { Conversation = FirstConversation, Person = PersonB, Categories = ["zqx-cat-a"], Principal = "zqx-cat-a", IsPrincipalDerived = false, Support = [new("ZQX9", 0, 4), new(Emptied, 1, 2)] },
            Reading with { Item = "ZQX2", Scope = new DatasetScope("ZQX2", Emptied, true, 3) },
            new() { Item = Undecidable, Person = PersonB, IsPrincipalDerived = false, UndecidedReason = "zqx-motivo" },
            new() { Item = Undecidable, Person = PersonA, Categories = ["zqx-cat-a"], Principal = "zqx-cat-a", IsPrincipalDerived = false },
            Reading with { Item = Emptied },
            Reading with { Item = Stricter },
        ],
        Resolutions =
        [
            new("ZQX9", PersonB, "other_does_not_fit", null),
            new(Undecidable, null, "taxonomy_reason", "zqx-motivo"),
            new(Emptied, PersonA, "other", null),
        ],
        Campaign = new DatasetCampaign
        {
            Rules = new DatasetRules
            {
                Form = "conversation",
                PairPercent = 71,
                RepeatPercent = 12,
                RepeatDays = 14,
                FloorPercent = 5,
                BoundaryTolerance = 3,
                Credit = "jaccard",
                Distance = "nominal",
                Arbitration = "zqx-arbitragem",
                Stop = "all_decided",
            },
            Seed = "5eed00",
            IsDrawnByCode = true,
            People = [new(PersonB, HasLeft: true), new(PersonA, HasLeft: false)],
            Drawn = [new("ZQX9", [PersonB, PersonA], true), Drawn("ZQX8"), Drawn(Undecidable), Drawn(Emptied), Drawn(Stricter), new("ZQX2", [], true)],
        },
        Taxonomy = new DatasetTaxonomy(
            """
            { "version": "ensaio-1",
              "categories": [
                {"id": "zqx-cat-a", "label": "ROTULO_A", "definition": "DEFINIÇÃO_A", "includes": ["EXEMPLO_1"], "excludes": ["EXEMPLO_2", "EXEMPLO_3"], "parent": null, "key": "1"},
                {"id": "zqx-cat-b", "label": "ROTULO_B", "definition": "DEFINICAO_B", "includes": ["EXEMPLO_4"], "excludes": [], "parent": null, "key": "2"}],
              "axes": [{"id": "zqx-eixo", "label": "ROTULO_EIXO", "values": [{"id": "alto", "label": "ROTULO_VALOR"}]}], "undecided_reasons": [{"id": "zqx-motivo", "label": "ROTULO_MOTIVO"}] }
            """,
            ["zqx-cat-a"]),
        StaleSupports = 0,
        WholeReadingsLeftOut = 0,
        LegalBasis = "zqx-base (art. 0)",
        ShiftDays = Days,
    };

    internal static readonly DatasetCut Cut = new()
    {
        CoreVersion = "9.9.9",
        SanitizationVersion = "7",
        Request = new ExportRequest("zqx_media", LeavesOut: true),
        Conditions = ["zqx_restrita", "zqx_media", "zqx_aberta"],
        Floors = new ExportFloors(3, 1, 4),
        SealWords = "PALAVRAS_DO_SELO",
    };

    internal static readonly DatasetDelivery Delivery = new("zqx-marca-1", 41, "aa11");

    /// <summary>The same records in the reverse order.</summary>
    internal static DatasetContent Reversed => Content with
    {
        Items = [.. Content.Items.Reverse()],
        Readings = [.. Content.Readings.Reverse().Select(reading => reading with { Categories = [.. reading.Categories.Reverse()], Support = [.. reading.Support.Reverse()] })],
        Resolutions = [.. Content.Resolutions.Reverse()],
        Campaign = Content.Campaign with { People = [.. Content.Campaign.People.Reverse()], Drawn = [.. Content.Campaign.Drawn.Reverse()] },
    };

    /// <summary>The content once nothing of the campaign is missing.</summary>
    internal static DatasetContent Whole => Content with
    {
        Selection = Content.Selection with { LeftOut = [new("reason:zqx-motivo", 1)] },
        Campaign = Content.Campaign with { Drawn = [.. Content.Campaign.Drawn.Where(item => item.Code is not (Emptied or Stricter))] },
    };

    internal static string TextOf(DatasetFile file) => Encoding.UTF8.GetString(file.Content.Span);

    internal static string TextOf(DatasetContent content, string name) => TextOf(DatasetWriter.Of(content).Single(file => file.Name == name));

    internal static JsonObject[] LinesOf(DatasetContent content, string name) =>
        [.. TextOf(content, name).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!.AsObject())];

    internal static JsonObject ObjectOf(DatasetContent content, string name) => JsonNode.Parse(TextOf(content, name))!.AsObject();

    internal static DatasetFile ManifestOf(DatasetContent content, DatasetCut? cut = null, DatasetDelivery? delivery = null) =>
        DatasetManifest.Of(content, DatasetWriter.Of(content), cut ?? Cut, delivery ?? Delivery);

    internal static string DigestOf(DatasetContent content) => DatasetArchive.DigestOf(DatasetArchive.SumsOf(DatasetWriter.Of(content)));

    internal static string[] NamesOfTheTrue(JsonNode written) =>
        [.. written.AsObject().Where(field => field.Value?.GetValueKind() == JsonValueKind.True).Select(field => field.Key)];

    internal static string?[] Texts(IEnumerable<JsonNode?> nodes) => [.. nodes.Select(node => (string?)node)];

    private static DatasetItem Item(string code, long conversation, int position) => new()
    {
        Code = code,
        Conversation = conversation,
        Position = position,
        AuthorMarker = "AUTOR_1",
        Form = "conversation",
        Text = $"TEXTO_{code}: é\n\"fim\"",
        SanitizationVersion = "7",
        ModelVersion = Model,
    };

    private static DatasetDrawnItem Drawn(string code) => new(code, [], IsRepeated: false);
}
