using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Tests.Releasing;

/// <summary>The page that releases one finding: what it shows of it, the reasons it takes, and what it says when it does not open.</summary>
public sealed class ReleaseFindingRenderTests
{
    private const string Written = "000.000.000-01";

    private static readonly KeptFinding OfAnItem = new(7, 1240, new FoundStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.Document) { Code = "ZQX1" }, false);

    private static readonly KeptFinding OutsideThem = new(8, null, new FoundStretch("campanha.json", 1, 2, 0, 14, ResidueKind.MapName), false);

    [Fact]
    public async Task FindingOfAnItemIsShownWithItsStretchAndItsReasonsAndNoneIsChosen()
    {
        var page = await RenderAsync(OfAnItem, new ReleaseStretch(Written));

        Assert.Equal("Liberar este trecho?", page.QuerySelector("h1")!.TextContent);
        Assert.Contains("Item 1240", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(Written, page.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains("Vale só para este trecho.", page.Body.TextContent, StringComparison.Ordinal);
        Assert.Equal(["ProtocolNumber", "Amount", "InventedExample", "Other"], Reasons(page).Select(reason => reason.Value));
        Assert.DoesNotContain(Reasons(page), reason => reason.IsChecked);
        Assert.Equal("/exportacoes/12/liberar/7", page.QuerySelector("form")!.GetAttribute("action"));
        Assert.DoesNotContain("Escolha o motivo.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindingOutsideTheItemsSaysHowFarItsReleaseGoes()
    {
        var page = await RenderAsync(OutsideThem, new ReleaseStretch(Written));

        Assert.Contains("Fora dos itens", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Vale para este texto em todo lugar fora dos itens.", page.Body.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Vale só para este trecho.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingReasonIsSaidAtItsField()
    {
        var page = await RenderAsync(OfAnItem, new ReleaseStretch(Written), isMissing: true);

        Assert.Contains("Escolha o motivo.", page.QuerySelector("fieldset")!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "este trecho não pôde ser aberto")]
    [InlineData(true, "a cadeia de custódia não aceitou o registro")]
    public async Task StretchThatDoesNotOpenIsNotReleased(bool isNotRecorded, string said)
    {
        var page = await RenderAsync(OfAnItem, new ReleaseStretch(null, isNotRecorded));

        Assert.Contains(said, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
        Assert.NotNull(page.QuerySelector($"a[href='{ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, 12)}']"));
    }

    [Fact]
    public void StretchIsNotToldWhenItIsWrittenOut() => Assert.DoesNotContain(Written, new ReleaseStretch(Written).ToString(), StringComparison.Ordinal);

    private static IHtmlInputElement[] Reasons(IHtmlDocument page) => [.. page.QuerySelectorAll("input[type=radio]").Cast<IHtmlInputElement>()];

    private static Task<IHtmlDocument> RenderAsync(KeptFinding finding, ReleaseStretch stretch, bool isMissing = false) => ScreenPattern.DocumentAsync(
        typeof(ReleaseFindingScreen),
        new Dictionary<string, object?>
        {
            [nameof(ReleaseFindingScreen.Request)] = 12L,
            [nameof(ReleaseFindingScreen.Finding)] = finding,
            [nameof(ReleaseFindingScreen.Stretch)] = stretch,
            [nameof(ReleaseFindingScreen.IsMissing)] = isMissing
        });
}
