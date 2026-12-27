using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the screens of the request to export draw of each state, and what they keep from saying.</summary>
public sealed class ExportScreensRenderTests
{
    private const string Obstacles = "impedimentos";
    private const string Limits = "minimos";
    private const string NotChecked = "A condição de uso e os mínimos ainda não foram conferidos";

    [Fact]
    public async Task SetThatNothingStopsShowsWhatLeavesAndAsksForWhomAndUnderWhat()
    {
        var page = await PageAsync(View(Standing));

        Assert.Empty(RowsOf(page, Obstacles));
        Assert.Equal(["5 itens", "1 item"], page.QuerySelectorAll("dd").Take(2).Select(TextOf));
        Assert.Equal([["Sem conteúdo disponível", "1"]], RowsOf(page, "fora"));
        Assert.Equal([["Itens no total", "4", "5", "Atende"], [$"Menor categoria: {B}", "2", "2", "Atende"], ["Maior categoria dividida pela menor", "até 3", "1,5", "Atende"]], RowsOf(page, Limits));
        Assert.Equal(ScreenPaths.ExportNew, page.QuerySelector("form")!.GetAttribute("action"));
        Assert.Equal("7", page.QuerySelector<IHtmlInputElement>($"[name={ExportAsked.CampaignField}]")!.Value);
        Assert.Equal(Strict, page.QuerySelector<IHtmlInputElement>($"[name={ExportAsked.ConditionField}]:checked")!.Value);
    }

    [Fact]
    public async Task EveryObstacleIsSaidAtOnce()
    {
        var page = await PageAsync(View(Blocked, floors: new ExportFloors(40, 9, 1)));

        Assert.Equal(
            [
                "Conjunto sintético incompleto", "Parecer desatualizado", "Relato de dado pessoal aberto", "Texto retido", "Itens abaixo do mínimo", "Categoria abaixo do mínimo", "Categoria abaixo do mínimo",
                "Categorias desproporcionais", "Deslocamento das datas"
            ],
            RowsOf(page, Obstacles).Select(row => row[0]));
        Assert.Null(page.QuerySelector("form"));
    }

    [Fact]
    public async Task ItemThatWaitsLeavesTheConditionAndTheLimitsUncheckedAndTheScreenSaysSo()
    {
        var page = await PageAsync(View(Waiting));

        Assert.Contains(NotChecked, Assert.Single(page.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Equal(["Item à espera"], RowsOf(page, Obstacles).Select(row => row[0]));
        Assert.Empty(RowsOf(page, Limits));
        Assert.Null(page.QuerySelector("form"));
        Assert.DoesNotContain(NotChecked, (await PageAsync(View(Standing))).Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LimitTheDomainDoesNotDeclareIsNamedAndNothingIsAsked()
    {
        var page = await PageAsync(View(Standing, floors: new ExportFloors(4, null, null)));

        Assert.Equal([["Itens por categoria", "Não declarado"], ["Maior categoria dividida pela menor", "Não declarado"]], RowsOf(page, "a-declarar"));
        Assert.Contains(ReleaseObstacles.Server, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
    }

    [Fact]
    public async Task RecipientIsRequired()
    {
        var page = await PageAsync(View(Standing), Typed with { Recipient = "" });

        var field = page.GetElementById(ExportAsked.RecipientField)!;
        Assert.Equal("true", field.GetAttribute("aria-invalid"));
        Assert.True(field.HasAttribute("autofocus"));
        Assert.Equal("Informe quem recebe.", TextOf(Assert.Single(page.QuerySelectorAll(".field__error"))));
        Assert.Contains(Assert.Single(page.QuerySelectorAll(".field__error")).Id!, field.GetAttribute("aria-describedby")!.Split(' '));
        Assert.Equal(Contract, page.QuerySelector<IHtmlInputElement>($"#{ExportAsked.ContractField}")!.Value);
    }

    [Fact]
    public async Task ChoiceThatDoesNotSolveComesBackWithWhatWasTyped()
    {
        var page = await PageAsync(View(Standing, Open), Typed with { Condition = Open });

        Assert.Equal([["Condição que o contrato não cobre", $"{Strict}: 1 item", "Neste pedido"]], RowsOf(page, Obstacles));
        Assert.Equal((Recipient, Contract), (ValueOf(page, ExportAsked.RecipientField), ValueOf(page, ExportAsked.ContractField)));
        Assert.Contains($"O conjunto tem material de condição {Strict}.", page.QuerySelector("form")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageLeftBehindSaysAnotherCampaignClosed()
    {
        var page = await PageAsync(View(Standing), Typed with { Campaign = 6 });

        Assert.Contains("outra campanha encerrou depois que a página abriu", Assert.Single(page.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Equal("7", page.QuerySelector<IHtmlInputElement>($"[name={ExportAsked.CampaignField}]")!.Value);
    }

    [Theory]
    [InlineData("pronta")]
    [InlineData("impedida")]
    [InlineData("a-espera")]
    [InlineData("sem-minimo")]
    [InlineData("faltou")]
    [InlineData("condicao")]
    [InlineData("sem-campanha")]
    public async Task NoStateSaysTheTextsWereAuditedNorTellsTheRecipientOutsideItsField(string slug)
    {
        var (view, asked) = States[slug];
        var page = await PageAsync(view, asked);

        Assert.All(["auditoria", "resíduo", "aprovado", Recipient, Contract], word => Assert.DoesNotContain(word, page.Body!.TextContent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ListTellsEachRequestWaitingAndLeadsToNoPageThatIsNotThere()
    {
        var page = await ListAsync(new ExportPage([new ListedExport(12, 1240, new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero))], 1), sent: true);

        Assert.Equal([["Exportação 12", "À espera de aprovação", "1.240", "20/12/2026"]], RowsOf(page, "pedidos"));
        Assert.Empty(page.QuerySelectorAll("[aria-labelledby='pedidos-legenda'] a"));
        Assert.Contains("Falta outra pessoa da Curadoria aprovar.", Assert.Single(page.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmptyListAndPagePastTheEndSayWhichTheyAre()
    {
        Assert.Contains("Nenhum pedido de exportação.", (await ListAsync(new ExportPage([], 0))).Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Esta página não tem pedidos.", (await ListAsync(new ExportPage([], 3))).Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatWasTypedIsNotWrittenAsText()
    {
        Assert.DoesNotContain(Recipient, Typed.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Contract, Typed.ToString(), StringComparison.Ordinal);
    }

    private static Task<IHtmlDocument> PageAsync(ReleaseView? view, ExportAsked? asked = null) => ScreenPattern.DocumentAsync(
        typeof(ExportRequestScreen), new Dictionary<string, object?> { [nameof(ExportRequestScreen.View)] = view, [nameof(ExportRequestScreen.Asked)] = asked });

    private static Task<IHtmlDocument> ListAsync(ExportPage found, bool sent = false) => ScreenPattern.DocumentAsync(
        typeof(ExportListScreen), new Dictionary<string, object?> { [nameof(ExportListScreen.Found)] = found, [nameof(ExportListScreen.Sent)] = sent });

    private static string? ValueOf(IHtmlDocument page, string id) => page.QuerySelector<IHtmlInputElement>($"#{id}")!.Value;

    private static string[][] RowsOf(IHtmlDocument page, string table) =>
        [.. page.QuerySelectorAll($"[aria-labelledby='{table}-legenda'] tbody tr").Select(row => row.Children.Select(TextOf).ToArray())];

    private static string TextOf(IElement element) => element.TextContent.Trim();
}
