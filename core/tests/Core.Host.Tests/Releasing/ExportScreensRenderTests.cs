using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the screens of the request to export draw of each state, and what they keep from saying.</summary>
public sealed class ExportScreensRenderTests
{
    private const string Obstacles = "impedimentos";
    private const string Limits = "minimos";
    private const string NotChecked = "a condição de uso e os mínimos ainda não foram conferidos";

    [Fact]
    public async Task SetThatNothingStopsShowsWhatLeavesAndAsksForWhomAndUnderWhat()
    {
        var page = await PageAsync(View(Standing));

        Assert.Empty(RowsOf(page, Obstacles));
        Assert.Equal(["Saem", "Ficam fora", "Sem conteúdo disponível"], page.QuerySelectorAll("dt").Take(3).Select(TextOf));
        Assert.Equal(["5 itens", "1 item", "1 item"], page.QuerySelectorAll("dd").Take(3).Select(TextOf));
        Assert.Equal(ScreenPaths.Opinion, page.QuerySelector("details a")!.GetAttribute("href"));
        Assert.Equal([["Itens no total", "4", "Atende"], ["Itens por categoria", "2", "Atende"], ["Maior categoria dividida pela menor", "até 3", "Atende"]], RowsOf(page, Limits));
        Assert.Equal(ScreenPaths.ReleaseNew, page.QuerySelector("form")!.GetAttribute("action"));
        Assert.Equal("7", page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.CampaignField}]")!.Value);
        Assert.Equal(Strict, page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
    }

    [Fact]
    public async Task EveryObstacleIsSaidAtOnce()
    {
        var page = await PageAsync(View(Blocked, floors: new ExportFloors(40, 9, 1)));

        Assert.Equal(
            [
                "Conjunto sintético incompleto", "Parecer desatualizado", "Relato de dado pessoal aberto", "Texto retido", "Itens abaixo do mínimo", "Categoria abaixo do mínimo",
                "Categorias desproporcionais", "Deslocamento das datas"
            ],
            RowsOf(page, Obstacles).Select(row => row[0]));
        Assert.Equal([["Itens no total", "40", "Não atende"], ["Itens por categoria", "9", "Não atende"], ["Maior categoria dividida pela menor", "até 1", "Não atende"]], RowsOf(page, Limits));
        Assert.Null(page.QuerySelector("details a"));
        Assert.Null(page.QuerySelector("form"));
    }

    [Theory]
    [InlineData(OpinionStanding.Ready, true)]
    [InlineData(OpinionStanding.NotReady, true)]
    [InlineData(OpinionStanding.Outdated, false)]
    [InlineData(OpinionStanding.None, false)]
    public async Task OnlyAnOpinionOfTheSetAsItIsIsLedToForTheReasons(OpinionStanding opinion, bool leads)
    {
        var page = await PageAsync(View(Standing with { Opinion = opinion }));

        Assert.NotNull(page.QuerySelector("details"));
        Assert.Equal(leads ? ScreenPaths.Opinion : null, page.QuerySelector("details a")?.GetAttribute("href"));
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

        var field = page.GetElementById(ReleaseAsked.RecipientField)!;
        Assert.Equal("true", field.GetAttribute("aria-invalid"));
        Assert.True(field.HasAttribute("autofocus"));
        Assert.Equal("Informe quem recebe.", TextOf(Assert.Single(page.QuerySelectorAll(".field__error"))));
        Assert.Contains(Assert.Single(page.QuerySelectorAll(".field__error")).Id!, field.GetAttribute("aria-describedby")!.Split(' '));
        Assert.Equal(Contract, page.QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.ContractField}")!.Value);
    }

    [Fact]
    public async Task RequestThatCameTooSoonSaysHowLongToWaitAndKeepsWhatWasTyped()
    {
        var page = await ScreenPattern.DocumentAsync(
            typeof(ReleaseRequestScreen),
            new Dictionary<string, object?> { [nameof(ReleaseRequestScreen.View)] = View(Standing), [nameof(ReleaseRequestScreen.Asked)] = Typed, [nameof(ReleaseRequestScreen.Wait)] = 42 });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.EndsWith(
            "Você pediu uma exportação há 18 segundos. Tente de novo em 42 segundos. O pedido anterior conta mesmo se a página dele não chegou a abrir.", TextOf(notice), StringComparison.Ordinal);
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.Equal("O que você digitou continua na tela.", TextOf(page.QuerySelector("form + .field__hint")!));
        Assert.Equal((Recipient, Contract), (ValueOf(page, ReleaseAsked.RecipientField), ValueOf(page, ReleaseAsked.ContractField)));
        Assert.Equal(Strict, page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
        Assert.Empty(page.QuerySelectorAll(".field__error"));
    }

    [Theory]
    [InlineData(ReleaseAsked.Longest, 0)]
    [InlineData(ReleaseAsked.Longest + 1, 2)]
    public async Task WhoReceivesAndTheContractHaveALongestLength(int length, int errors)
    {
        var typed = Typed with { Recipient = new string('q', length), Contract = new string('q', length) };

        var page = await PageAsync(View(Standing), typed);

        Assert.Equal(Enumerable.Repeat("Use até 200 caracteres.", errors), page.QuerySelectorAll(".field__error").Select(TextOf));
        Assert.Equal(errors == 0, View(Standing).Takes(typed));
    }

    [Fact]
    public async Task ChoiceThatDoesNotSolveComesBackWithWhatWasTyped()
    {
        var page = await PageAsync(View(Standing, Open), Typed with { Condition = Open });

        Assert.Equal([["Condição que o contrato não cobre", $"{Strict}: 1 item", "Neste pedido"]], RowsOf(page, Obstacles));
        Assert.Equal((Recipient, Contract), (ValueOf(page, ReleaseAsked.RecipientField), ValueOf(page, ReleaseAsked.ContractField)));
        Assert.Contains($"O conjunto tem material de condição {Strict}.", page.QuerySelector("form")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageLeftBehindSaysAnotherCampaignClosed()
    {
        var page = await PageAsync(View(Standing), Typed with { Campaign = 6 });

        Assert.Contains("outra campanha encerrou depois que a página abriu", Assert.Single(page.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Equal("7", page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.CampaignField}]")!.Value);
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
    public async Task ListTellsEachRequestWaitingAndLeadsToItsPage()
    {
        var page = await ListAsync(new ExportPage([Asked with { Check = null, Totals = new ExportTotals(1240, 0, 0) }], 1), sent: true);

        var row = Assert.Single(RowsOf(page, "pedidos"));
        Assert.Equal(["Exportação 12", "À espera de aprovação", "1.240", "20/12/2026", "Ainda não produzido", "Abrir o histórico da exportação 12"], row.Where((_, column) => column != 2));
        Assert.StartsWith("Conferindo", row[2], StringComparison.Ordinal);
        Assert.Equal(
            ["/exportacoes/12/aprovacao", "/exportacoes/12/historico"], page.QuerySelectorAll("[aria-labelledby='pedidos-legenda'] a").Select(link => link.GetAttribute("href")));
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

    // Nothing was sent yet, so the page neither refuses nor says that nothing was asked for.
    [Fact]
    public async Task FormFilledFromAnEarlierRequestIsNotToldAsOneGivenBack()
    {
        var page = await AgainAsync(View(Standing, Open), Typed with { Condition = Open, LeavesOut = true }, Opened);

        Assert.Equal((Recipient, Contract), (ValueOf(page, ReleaseAsked.RecipientField), ValueOf(page, ReleaseAsked.ContractField)));
        Assert.Equal(Open, page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
        Assert.True(page.QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.LeavesOutField}")!.IsChecked);
        Assert.Empty(page.QuerySelectorAll(".notice"));
        Assert.DoesNotContain("nada foi pedido", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "status", "só são copiados para quem fez o pedido")]
    [InlineData(ContentReadOutcome.NotRecorded, "alert", "a cadeia de custódia não aceitou o registro da leitura")]
    [InlineData(ContentReadOutcome.LabelMissing, "alert", "fale com a Administração técnica")]
    public async Task FieldsThatWereNotCopiedComeEmptyWithTheReasonAndWithoutAnError(ContentReadOutcome? outcome, string role, string told)
    {
        var page = await AgainAsync(View(Standing), Typed with { Recipient = "", Contract = "" }, outcome is { } ended ? new ExportParties(ended) : null);

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal(role, notice.GetAttribute("role"));
        Assert.Contains(told, notice.TextContent, StringComparison.Ordinal);
        Assert.All([ReleaseAsked.RecipientField, ReleaseAsked.ContractField], id => Assert.True(string.IsNullOrEmpty(ValueOf(page, id))));
        Assert.DoesNotContain("Informe", page.Body!.TextContent, StringComparison.Ordinal);
    }

    private static Task<IHtmlDocument> AgainAsync(ReleaseView view, ReleaseAsked asked, ExportParties? parties) => ScreenPattern.DocumentAsync(
        typeof(ReleaseRequestScreen),
        new Dictionary<string, object?>
        {
            [nameof(ReleaseRequestScreen.View)] = view,
            [nameof(ReleaseRequestScreen.Asked)] = asked,
            [nameof(ReleaseRequestScreen.IsCopied)] = true,
            [nameof(ReleaseRequestScreen.Parties)] = parties
        });

    private static Task<IHtmlDocument> PageAsync(ReleaseView? view, ReleaseAsked? asked = null) => ScreenPattern.DocumentAsync(
        typeof(ReleaseRequestScreen), new Dictionary<string, object?> { [nameof(ReleaseRequestScreen.View)] = view, [nameof(ReleaseRequestScreen.Asked)] = asked });

    private static Task<IHtmlDocument> ListAsync(ExportPage found, bool sent = false) =>
        ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), new Dictionary<string, object?>(Listing(found)) { [nameof(ReleaseListScreen.Sent)] = sent });

    private static string? ValueOf(IHtmlDocument page, string id) => page.QuerySelector<IHtmlInputElement>($"#{id}")!.Value;

    private static string[][] RowsOf(IHtmlDocument page, string table) =>
        page.QuerySelector($"[aria-labelledby='{table}-legenda']") is { } found ? ScreenPattern.RowsOf(found) : [];

    private static string TextOf(IElement element) => element.TextContent.Trim();
}
