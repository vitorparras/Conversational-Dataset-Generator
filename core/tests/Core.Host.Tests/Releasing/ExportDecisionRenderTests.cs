using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Agreement;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the pages of a request to export draw: the button to approve only when it can be approved, who receives it only to who decides, and what changed by the totals alone.</summary>
public sealed class ExportDecisionRenderTests
{
    [Theory]
    [InlineData("decidir", true)]
    [InlineData("decidir-barra", true)]
    [InlineData("decidir-conferindo", false)]
    [InlineData("decidir-mudou", false)]
    [InlineData("decidir-impedida", false)]
    [InlineData("decidir-sem-registro", false)]
    public async Task ApprovingIsOfferedOnlyWhenItCanBeAndRefusingAlways(string slug, bool canApprove)
    {
        var page = await PageAsync(slug);

        Assert.Equal(canApprove ? "/exportacoes/12/aprovar" : null, page.GetElementById("aprovar")?.GetAttribute("href"));
        Assert.Equal("/exportacoes/12/recusar", page.GetElementById("recusar")!.GetAttribute("href"));
        Assert.Null(page.GetElementById("pedir"));
    }

    [Theory]
    [InlineData(ExportCheckOutcome.Changed)]
    [InlineData(ExportCheckOutcome.Unread)]
    [InlineData(null)]
    public async Task CheckThatDidNotEndWellLeavesNoApproval(ExportCheckOutcome? check)
    {
        var page = await PageAsync(Deciding(new ReleaseDecision(Asked with { Check = check }, View(Standing)), Opened));

        Assert.Null(page.GetElementById("aprovar"));
        Assert.Contains(
            check is null ? "Este pedido não pode ser aprovado agora: a conferência ainda não terminou." : "Este pedido não pode ser aprovado agora.", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoDecidesReadsWhoReceivesTheTotalsAndTheLimits()
    {
        var page = await PageAsync("decidir");

        var facts = FactsOf(page);
        Assert.Equal((Recipient, Contract), (facts["Quem recebe"], facts["Contrato"]));
        Assert.Equal(("5 itens", "1 item", "1 item"), (facts["Saem"], facts["Ficam fora"], facts["Sem conteúdo disponível"]));
        Assert.Equal((Strict, "Pronto, 20/12/2026", "deslocadas em dias inteiros"), (facts["Condição de uso"], facts["Parecer"], facts["Datas"]));
        Assert.Contains("Pedido por zqx-curadora em 20/12/2026", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Atende", page.Body.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckThatStopsTheProductionIsWarnedAndStillApproved()
    {
        var (page, confirming) = (await PageAsync("decidir-barra"), await ConfirmAsync(Stopped, Opened));

        Assert.Contains("Se for aprovado, a produção vai parar nesses itens.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("a produção vai parar nesses itens", Assert.Single(confirming.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Empty((await ConfirmAsync(Asked, Opened)).QuerySelectorAll(".notice"));
    }

    [Fact]
    public async Task SetThatChangedIsToldByTheTotalsThenAndNow()
    {
        var page = await PageAsync("decidir-mudou");

        Assert.Equal([["Saem", "5", "4"], ["Ficam fora", "1", "2"], ["Sem conteúdo disponível", "1", "2"]], ScreenPattern.RowsOf(page));
        Assert.DoesNotContain("O que impede", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Os totais são os mesmos", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyASetOfAnotherDigestWithTheSameTotalsSaysTheContentChanged()
    {
        const string Same = "Os totais são os mesmos; o conteúdo mudou.";

        var changed = await PageAsync(Deciding(new ReleaseDecision(Asked with { Digest = "zqx-outra" }, View(Standing)), Opened));
        var stopped = await PageAsync(Deciding(new ReleaseDecision(Asked, View(Standing with { OpenReports = 2 })), Opened));

        Assert.Contains(Same, changed.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(Same, stopped.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("O que impede", stopped.Body.TextContent, StringComparison.Ordinal);
        Assert.All([changed, stopped], page => Assert.Null(page.GetElementById("aprovar")));
    }

    [Fact]
    public async Task ItemThatWaitsIsToldAsWhatStopsItAndNotAsAChange()
    {
        var page = await PageAsync("decidir-impedida");

        Assert.Contains("Item à espera", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("o conjunto mudou depois do pedido", page.Body.TextContent, StringComparison.Ordinal);
        Assert.False(FactsOf(page).ContainsKey("Parecer"));
    }

    [Fact]
    public async Task SelectionThatCouldNotBeMadeAgainIsSaidAndNotApproved()
    {
        var page = await PageAsync(Deciding(new ReleaseDecision(Asked, null), Opened));

        Assert.Contains("o conjunto não pôde ser selecionado de novo como foi pedido", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.GetElementById("aprovar"));
    }

    [Theory]
    [InlineData(ContentReadOutcome.NotRecorded, "a cadeia de custódia não aceitou o registro")]
    [InlineData(ContentReadOutcome.LabelMissing, "quem recebe e o contrato não puderam ser abertos")]
    public async Task WhoReceivesNotOpenedIsSaidAndNothingIsApproved(ContentReadOutcome outcome, string words)
    {
        var page = await PageAsync(Deciding(new ReleaseDecision(Asked, View(Standing)), new ExportParties(outcome)));

        Assert.Contains(words, Assert.Single(page.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Null(page.GetElementById("aprovar"));
        Assert.False(FactsOf(page).ContainsKey("Quem recebe"));
    }

    [Fact]
    public async Task OwnRequestThatWaitsSaysOnlyThatAnotherPersonApproves()
    {
        var page = await PageAsync("proprio");

        Assert.Equal(["Você fez este pedido. Outra pessoa da Curadoria aprova."], page.QuerySelectorAll("p").Select(TextOf));
        Assert.Equal(["Voltar"], page.QuerySelectorAll("a").Select(TextOf));
        Assert.Empty(page.QuerySelectorAll("dt"));
    }

    [Theory]
    [InlineData("proprio-recusado", "Recusado: Destinatário ou contrato errado", true)]
    [InlineData("aprovado", "Aprovado até 27/12/2026", false)]
    [InlineData("aprovado-mudou", "Aprovação sem validade", true)]
    [InlineData("vencido", "Aprovação vencida em 27/12/2026", true)]
    public async Task DecidedRequestTellsWhereItStandsAndAsksForAnotherWhenItNoLongerHolds(string slug, string standing, bool another)
    {
        var page = await PageAsync(slug);

        Assert.Equal(standing, ScreenPattern.Read(page.QuerySelector(".mark")!));
        Assert.Equal(another ? "Pedir de novo" : null, page.GetElementById("pedir")?.TextContent.Trim());
        Assert.Equal(another ? $"{ScreenPaths.ReleaseNew}?{ReleaseAsked.AgainKey}={Asked.Id}" : null, page.GetElementById("pedir")?.GetAttribute("href"));
        Assert.All(["aprovar", "recusar"], id => Assert.Null(page.GetElementById(id)));
        Assert.All([Recipient, Contract], word => Assert.DoesNotContain(word, page.Body!.TextContent, StringComparison.Ordinal));
        Assert.Equal(slug == "aprovado-mudou", page.Body!.TextContent.Contains("o conjunto mudou depois da aprovação. Faça outro pedido.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DecisionJustTakenIsConfirmedAsItStands()
    {
        var approved = await PageAsync("aprovado");
        var refused = await PageAsync(Deciding(new ReleaseDecision(Refused, null), isJustDecided: true));
        var expired = await PageAsync(Deciding(new ReleaseDecision(Approved with { Standing = ExportRequestStanding.Expired }, null), isJustDecided: true));

        Assert.Contains("a aprovação foi gravada", Assert.Single(approved.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Contains("a recusa foi gravada", Assert.Single(refused.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
        Assert.Empty(expired.QuerySelectorAll(".notice"));
    }

    [Fact]
    public async Task ConfirmingTellsForHowLongAndSendsToTheRightAddress()
    {
        var (approving, refusing) = (await ConfirmAsync(Asked, Opened), await ConfirmAsync(Asked, null, isMissing: true));

        Assert.Contains("A aprovação vale por 7 dias, ou até o conjunto mudar.", approving.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal((Recipient, "5 itens", "1 item"), (FactsOf(approving)["Quem recebe"], FactsOf(approving)["Saem"], FactsOf(approving)["Ficam fora"]));
        Assert.Equal($"{Strict}; o material mais restrito fica fora", FactsOf(await ConfirmAsync(Asked with { LeavesOut = true }, Opened))["Condição de uso"]);
        Assert.Equal("/exportacoes/12/aprovar", approving.QuerySelector("form")!.GetAttribute("action"));
        Assert.Equal("/exportacoes/12/recusar", refusing.QuerySelector("form")!.GetAttribute("action"));
        Assert.Equal(
            [("WrongSet", "Conjunto errado"), ("WrongRecipient", "Destinatário ou contrato errado"), ("WrongCondition", "Condição de uso errada"), ("Other", "Outro")],
            refusing.QuerySelectorAll<IHtmlInputElement>("input[type=radio]").Select(input => (input.Value, TextOf(input.ParentElement!))));
        Assert.Contains("Escolha o motivo.", refusing.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Escolha o motivo.", (await ConfirmAsync(Asked, null)).Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(refusing.QuerySelectorAll("dt"));
    }

    [Fact]
    public async Task ListPutsFirstWhatWaitsForThePersonAndMarksTheirOwn()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), Listing(new ExportPage([Refused with { Id = 14, RequestedBy = 9 }, Asked], 2), new ExportPage([Asked], 21)));

        var tables = page.QuerySelectorAll("table").Select(table => ScreenPattern.RowsOf(table)).ToArray();
        Assert.Equal(["Exportação 12"], tables[0].Select(row => row[0]));
        Assert.Contains("há mais 20.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal([true, false], tables[1].Select(row => row[1].Contains("Você pediu", StringComparison.Ordinal)));
        Assert.StartsWith("Recusado: Destinatário ou contrato errado", tables[1][0][1], StringComparison.Ordinal);
        Assert.Null((await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), Listing(new ExportPage([Asked], 1)))).GetElementById("decidir"));
    }

    // Two readings that differ only in what a person answered of the item emptied since must read the same.
    [Fact]
    public async Task TwoReadingsOfAChangedSetDoNotTellWhatWasAnsweredOfAnItem()
    {
        static ExportItem Foreign(ExportItem item) => item with { Categories = [B], Labels = [B] };
        static ExportItem Undecided(ExportItem item) => item with { LeftOut = ReadinessItem.Neither };

        var pages = new List<string>();
        foreach (var answer in new Func<ExportItem, ExportItem>[] { item => item, Foreign })
        {
            pages.Add((await PageAsync(Deciding(new ReleaseDecision(Asked, View(With(answer))), Opened))).Body!.InnerHtml);
        }

        var left = await PageAsync(Deciding(new ReleaseDecision(Asked, View(With(Undecided))), Opened));

        Assert.Single(pages.Distinct(StringComparer.Ordinal));
        Assert.Equal([["Saem", "5", "4"], ["Ficam fora", "1", "2"], ["Sem conteúdo disponível", "1", "1"]], ScreenPattern.RowsOf(left));
        Assert.All([A, B, "Não decidível", "Condição mais restrita"], word => Assert.DoesNotContain(word, left.Body!.TextContent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TotalsNowAreTheOnesTheRequestWouldKeep()
    {
        var kept = new ExportRequestCounts
        {
            Items = 5,
            LeftOut = new Dictionary<string, int>(StringComparer.Ordinal) { [ExportItem.Emptied] = 1, [ReadinessItem.Neither] = 2 },
            Categories = new Dictionary<string, int>(StringComparer.Ordinal),
            Floors = new Dictionary<string, decimal>(StringComparer.Ordinal)
        };

        Assert.Equal(new ExportTotals(5, 3, 1), ExportTotals.Of(kept));
        Assert.Equal(new ExportTotals(5, 1, 1), new ReleaseDecision(Asked, View(Standing)).Totals);
    }

    // The digest covers what was answered, so the set is another one with any change of the second item.
    private static ExportStanding With(Func<ExportItem, ExportItem> change) =>
        Standing with { Opinion = OpinionStanding.Outdated, Items = [.. Standing.Items.Select((item, at) => at == 1 ? change(item) with { TextDigest = "texto-zqx" } : item)] };

    private static Task<IHtmlDocument> PageAsync(string slug) => PageAsync(Decisions[slug]);

    private static Task<IHtmlDocument> PageAsync(IDictionary<string, object?> given) => ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), given);

    private static Task<IHtmlDocument> ConfirmAsync(AskedExport request, ExportParties? parties, bool isMissing = false) => ScreenPattern.DocumentAsync(
        typeof(ReleaseConfirmScreen),
        new Dictionary<string, object?>
        {
            [nameof(ReleaseConfirmScreen.Request)] = request,
            [nameof(ReleaseConfirmScreen.Parties)] = parties,
            [nameof(ReleaseConfirmScreen.IsMissing)] = isMissing
        });

    private static Dictionary<string, string> FactsOf(IHtmlDocument page) =>
        page.QuerySelectorAll("dt").ToDictionary(TextOf, term => TextOf(term.NextElementSibling!), StringComparer.Ordinal);

    private static string TextOf(IElement element) => element.TextContent.Trim();
}
