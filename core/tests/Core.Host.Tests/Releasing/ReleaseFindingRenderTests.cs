using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>The page that releases one finding: what it shows of it, the reasons it takes, and what it says when it does not open.</summary>
public sealed class ReleaseFindingRenderTests
{
    private const string Written = "000.000.000-01";

    [Fact]
    public async Task FindingInItemIsShownWithItsStretchAndItsReasonsAndNoneIsChosen()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(Written));

        Assert.Equal("Liberar este trecho?", page.QuerySelector("h1")!.TextContent);
        Assert.Contains("Item 1240", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(Written, page.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains("Vale só para este trecho.", page.Body.TextContent, StringComparison.Ordinal);
        Assert.Equal(["ProtocolNumber", "Amount", "InventedExample", "Other"], Reasons(page).Select(reason => reason.Value));
        Assert.Contains("Outro trecho sem dono", page.QuerySelector("fieldset")!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(Reasons(page), reason => reason.IsChecked);
        Assert.Equal("/exportacoes/12/liberar/7", page.QuerySelector("form")!.GetAttribute("action"));
        Assert.DoesNotContain("Escolha o motivo.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FindingOutsideTheItemsSaysHowFarItsReleaseGoes(bool namesAnItem)
    {
        var page = await RenderAsync(namesAnItem ? InReading : OutsideThem, new ReleaseStretch(Written));

        Assert.Contains("Fora dos itens", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Vale para este texto em todo lugar fora dos itens.", page.Body.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Vale só para este trecho.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindingInTheManifestSaysItIsThere()
    {
        var page = await RenderAsync(InManifest, new ReleaseStretch(Written));

        Assert.Contains("No arquivo de descrição (manifesto.json)", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Fora dos itens", page.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains("Vale para este texto em todo lugar fora dos itens.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StretchWithMarkupIsWrittenAsText()
    {
        const string Marked = "<b id=\"zqx\">000</b><script>zqx()</script>";

        var page = await RenderAsync(InItem, new ReleaseStretch(Marked));

        Assert.Contains(Marked, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("#zqx"));
    }

    [Fact]
    public async Task WhoSeesPersonalDataIsToldNotToReleaseItAndWhatToDo()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(Written));

        Assert.Contains("Se for dado pessoal, não libere. Volte: ele precisa ser corrigido na origem, e depois é preciso fazer outro pedido.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("relat", page.Body.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FindingInTheTextOfAnItemIsReportedByItsPlaceAlone()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(Written) { IsInText = true });

        Assert.Contains("Se for dado pessoal, não libere: relate. Outra pessoa da Curadoria decide o relato", page.Body!.TextContent, StringComparison.Ordinal);
        var form = Assert.IsAssignableFrom<IHtmlFormElement>(page.GetElementById("relatar")!.Closest("form"));
        Assert.Equal(("post", "/exportacoes/12/liberar/7"), (form.Method, form.GetAttribute("action")));
        Assert.NotNull(form.QuerySelector($"input[type=hidden][name={ReleaseFindingScreen.ReportField}]"));
        Assert.DoesNotContain(Written, form.OuterHtml, StringComparison.Ordinal);
        Assert.Equal("Gravando o relato; a resposta pode levar alguns segundos.", form.QuerySelector($"#{form.GetAttribute("data-wait")}")!.GetAttribute("data-wait-text"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextWrittenAgainDuringTheReportIsSaidAndNothingWasReported(bool isTampered)
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(null) { IsReplaced = true }, isTampered: isTampered);

        Assert.EndsWith(
            "o texto deste item mudou enquanto o relato era gravado, e nada foi relatado. Volte: a produção diz se é preciso fazer outro pedido.",
            ScreenPattern.Read(Assert.Single(page.QuerySelectorAll(".notice"))),
            StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
    }

    [Fact]
    public async Task StretchThatDoesNotOpenWhileATamperingWaitsSaysWhatIsWaitedFor()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(null), isTampered: true);

        Assert.Contains("espera-se a decisão da Curadoria sobre a adulteração", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("produzir de novo", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TamperToDecideComesBeforeTheApprovalThatDoesNotHold()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(null) { IsUnapproved = true }, isTampered: true);

        Assert.Contains("espera-se a decisão da Curadoria sobre a adulteração", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("parecer e pedido novos", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StretchUnderAnApprovalThatDoesNotHoldSendsNobodyToProduceAgain()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(null) { IsUnapproved = true });

        Assert.EndsWith(
            "este trecho não pôde ser aberto, e nada foi liberado. A aprovação não vale agora: veja no pedido o que fazer. Com o parecer desatualizado, é preciso parecer e pedido novos.",
            ScreenPattern.Read(Assert.Single(page.QuerySelectorAll(".notice"))),
            StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
        ScreenPattern.SentencesAreShort(page.DocumentElement.OuterHtml);
    }

    [Fact]
    public async Task MissingReasonIsSaidAtItsField()
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(Written), isMissing: true);

        Assert.Contains("Escolha o motivo.", page.QuerySelector("fieldset")!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "este trecho não pôde ser aberto")]
    [InlineData(true, "a cadeia de custódia não aceitou o registro")]
    public async Task StretchThatDoesNotOpenIsNotReleased(bool isNotRecorded, string said)
    {
        var page = await RenderAsync(InItem, new ReleaseStretch(null, isNotRecorded));

        Assert.Contains(said, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
        Assert.NotNull(page.QuerySelector($"a[href='{ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, 12)}']"));
    }

    [Fact]
    public void StretchIsNotToldWhenItIsWrittenOut() => Assert.DoesNotContain(Written, new ReleaseStretch(Written).ToString(), StringComparison.Ordinal);

    private static IHtmlInputElement[] Reasons(IHtmlDocument page) => [.. page.QuerySelectorAll("input[type=radio]").Cast<IHtmlInputElement>()];

    private static Task<IHtmlDocument> RenderAsync(KeptFinding finding, ReleaseStretch stretch, bool isMissing = false, bool isTampered = false) => ScreenPattern.DocumentAsync(
        typeof(ReleaseFindingScreen),
        new Dictionary<string, object?>
        {
            [nameof(ReleaseFindingScreen.Request)] = 12L,
            [nameof(ReleaseFindingScreen.Finding)] = finding,
            [nameof(ReleaseFindingScreen.Stretch)] = stretch,
            [nameof(ReleaseFindingScreen.IsMissing)] = isMissing,
            [nameof(ReleaseFindingScreen.IsTampered)] = isTampered
        });
}
