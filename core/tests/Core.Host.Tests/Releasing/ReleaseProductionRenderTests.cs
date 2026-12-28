using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the page of a production draws: which check stopped it and why, what is offered to whom, and the page that asks for itself again only while something may change.</summary>
public sealed class ReleaseProductionRenderTests
{
    private const string Failed = "Não passou";

    [Theory]
    [InlineData(ExportRunCheck.Seal, "Selo", "a produção parou no selo. Peça à Administração técnica que confira o selo. Depois, quem fez o pedido pode produzir de novo.")]
    [InlineData(ExportRunCheck.Request, "Aprovação", "a produção parou ao conferir a aprovação, que agora vale. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Opinion, "Parecer", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Reports, "Relatos abertos", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Labels, "Categorias", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Condition, "Condição de uso", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Floors, "Mínimos", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Shift, "Datas deslocadas", "esta conferência não pôde ser feita ou já não impede.")]
    [InlineData(ExportRunCheck.Residue, "Dado pessoal", "Os itens não ficam guardados quando o servidor reinicia")]
    [InlineData(ExportRunCheck.Cases, "Frases de conferência", "esta conferência não pôde ser feita ou já não impede.")]
    public async Task StopIsNamedAndExplainedEvenAfterTheServerStartedAgain(ExportRunCheck stop, string name, string reason)
    {
        var page = await PageAsync(Producing(StoppedAt(stop)));

        Assert.Equal($"A produção parou em: {name}.", SaidBy(page));
        Assert.Contains(reason, NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal([name], ScreenPattern.RowsOf(page).Where(row => row[1] == Failed).Select(row => row[0]));
        Assert.Equal(["Ver o pedido"], page.QuerySelectorAll("a").Select(link => link.TextContent.Trim()));
    }

    // After the server started again the page only offers what the request still allows.
    [Theory]
    [InlineData(ExportRunCheck.Seal, "a produção parou no selo. Peça à Administração técnica que confira o selo. A aprovação não vale agora: veja no pedido o que fazer.")]
    [InlineData(ExportRunCheck.Request, "a produção parou ao conferir a aprovação, que não vale agora: veja no pedido o que fazer.")]
    public async Task StopToldAfterTheServerStartedAgainDoesNotSendToProduceWhatIsStopped(ExportRunCheck stop, string told)
    {
        ReleaseDecision[] stopped = stop == ExportRunCheck.Seal
            ? [new(Approved, View(Unmended)), new(Approved, View(Emptied)), new(Approved, null), new(Approved with { Standing = ExportRequestStanding.Expired }, View(Standing))]
            : [new(Approved, View(Unmended)), new(Approved, View(Waiting)), new(Approved, null)];

        foreach (var decision in stopped)
        {
            var given = Producing(StoppedAt(stop));
            given[nameof(ReleaseProductionScreen.Decision)] = decision;

            var page = await PageAsync(given);

            Assert.EndsWith(told, NoticeOf(page).Trim(), StringComparison.Ordinal);
            Assert.Null(page.GetElementById("produzir"));
            Assert.NotNull(page.GetElementById("pedido"));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalLostSinceIsToldAfterTheServerStartedAgain(bool isChanged)
    {
        var page = await PageAsync(isChanged
            ? Producing(StoppedAt(ExportRunCheck.Request), now: View(Emptied))
            : Producing(StoppedAt(ExportRunCheck.Request), request: Approved with { Standing = ExportRequestStanding.Expired }));

        Assert.EndsWith(isChanged ? "o conjunto mudou depois da aprovação. Faça outro pedido." : "a aprovação não vale mais. Faça outro pedido.", NoticeOf(page).Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SealThatWasNotSentIsToldApartFromTheOneThatIsMissing() =>
        Assert.Contains("o selo não chegou ao destino configurado, e sem ele nada é produzido. Peça à Administração técnica.", NoticeOf(await PageAsync("parou-selo")), StringComparison.Ordinal);

    [Fact]
    public async Task SetThatChangedIsToldByTheTotalsAndIsNotProducedAgain()
    {
        var page = await PageAsync("parou-mudou");

        Assert.Contains("o conjunto mudou depois da aprovação. Faça outro pedido.", NoticeOf(page), StringComparison.Ordinal);
        Assert.Contains(ScreenPattern.RowsOf(page), row => row is ["Saem", "5", "4"]);
        Assert.Null(page.GetElementById("produzir"));
    }

    [Fact]
    public async Task EverythingThatRefusesTheSetIsToldAtOnce()
    {
        var page = await PageAsync("parou-recorte");

        Assert.Contains("algo impede a saída. Nada foi produzido.", NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal(["Relatos abertos", "Datas deslocadas"], ScreenPattern.RowsOf(page).Where(row => row[1] == Failed).Select(row => row[0]));
        Assert.NotNull(page.GetElementById("impedimentos-legenda"));
    }

    [Fact]
    public async Task FindingLeadsToItsItem()
    {
        var page = await PageAsync("parou-dado-pessoal");

        Assert.Contains("há dado pessoal no que sairia. Corrija os itens e faça outro pedido.", NoticeOf(page), StringComparison.Ordinal);
        Assert.Contains(page.QuerySelectorAll("li a"), link => link.TextContent == "Item 1240");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    public async Task RecordThatWasNotCheckedIsToldWithoutSayingHowMany(int records)
    {
        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Residue), new ReleaseProgressNote(ExportRunCheck.Residue) { Unchecked = records }));

        Assert.EndsWith("há registros que não puderam ser conferidos contra os nomes da própria conversa. Fale com a Administração técnica.", NoticeOf(page).Trim(), StringComparison.Ordinal);
        Assert.DoesNotContain(NoticeOf(page) + SaidBy(page), char.IsDigit);
    }

    [Fact]
    public async Task FailureBeforeTheFirstAnswerIsNotToldAsARefusalNorAsChecksThatPassed()
    {
        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Request), new ReleaseProgressNote(ExportRunCheck.Request)));

        Assert.Contains("esta conferência não pôde ser feita", NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal(["Sem resultado", "Sem resultado", Failed, "Sem resultado"], ScreenPattern.RowsOf(page).Take(4).Select(row => row[1]));
    }

    [Fact]
    public async Task ApprovalThatNoLongerHoldsIsToldAndTheChecksBeforeItPassed()
    {
        var expired = Approved with { Standing = ExportRequestStanding.Expired };

        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Request), new ReleaseProgressNote(ExportRunCheck.Request) { View = View(Standing) }, request: expired));

        Assert.Contains("a aprovação não vale mais. Faça outro pedido.", NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal(["Passou", "Passou", Failed], ScreenPattern.RowsOf(page).Take(3).Select(row => row[1]));
    }

    [Fact]
    public async Task SealThatCouldNotBeMadeIsToldApartFromTheOneThatIsMissing()
    {
        var failed = await PageAsync(Producing(StoppedAt(ExportRunCheck.Seal), new ReleaseProgressNote(ExportRunCheck.Seal)));
        var missing = await PageAsync(Producing(StoppedAt(ExportRunCheck.Seal), new ReleaseProgressNote(ExportRunCheck.Seal) { View = View(Standing) }));

        Assert.Contains("esta conferência não pôde ser feita", NoticeOf(failed), StringComparison.Ordinal);
        Assert.Contains("falta guardar um selo depois da aprovação. Peça à Administração técnica.", NoticeOf(missing), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionThatWaitsSaysWhyAndIsNotToldAsBeingChecked()
    {
        var page = await PageAsync("produzindo-espera");

        Assert.Equal("A produção espera.", SaidBy(page));
        Assert.Contains("a chave de um texto não foi carregada, o banco falhou ou a chave mestra não foi lida. O servidor tenta de novo sozinho", NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal(["Passou", "Esperando", "Não começou"], ScreenPattern.RowsOf(page).Take(3).Select(row => row[1]));
    }

    [Fact]
    public async Task PageThatSaysTheChainIsBrokenIsNotFollowedEvenWithAProductionOpen()
    {
        var given = Producing(OpenRun, new ReleaseProgressNote(ExportRunCheck.Opinion), brokenAt: 41);

        var page = await PageAsync(given);

        Assert.Empty(page.QuerySelectorAll("[data-follow]"));
    }

    [Fact]
    public async Task ProducedExportSaysEveryCheckPassedAndWhatWasNotLookedFor()
    {
        var page = await PageAsync("produzida");

        Assert.Equal("Todas as conferências passaram.", SaidBy(page));
        Assert.Equal((11, true), (ScreenPattern.RowsOf(page).Length, ScreenPattern.RowsOf(page).All(row => row[1] == "Passou")));
        Assert.Contains("zqx-resumo", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("cobre os eventos até o 57", page.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains("não foram procurados nos textos de 3 itens: o serviço", page.Body.TextContent, StringComparison.Ordinal);
        Assert.Null(page.GetElementById("produzir"));
    }

    [Fact]
    public async Task ProducedExportToldByAnotherProcessDoesNotInventTheCount() =>
        Assert.Contains("não foram procurados: o serviço", (await PageAsync(Producing(MadeRun))).Body!.TextContent, StringComparison.Ordinal);

    [Fact]
    public async Task OpenProductionIsFollowedAndSaysWhereItIs()
    {
        var page = await PageAsync("produzindo");

        Assert.Equal("Conferindo: Parecer, 4 de 11.", SaidBy(page));
        Assert.True(page.GetElementById("producao")!.HasAttribute("data-follow"));
        Assert.Equal(["Passou", "Passou", "Passou", "Conferindo", "Não começou"], ScreenPattern.RowsOf(page).Take(5).Select(row => row[1]));
        Assert.Null(page.GetElementById("produzir"));
    }

    [Theory]
    [InlineData("produzir")]
    [InlineData("produzindo-espera")]
    [InlineData("cadeia-quebrada")]
    [InlineData("parou-selo")]
    [InlineData("produzida")]
    public async Task PageWithNothingBeingMadeDoesNotAskForItselfAgain(string slug) => Assert.Empty((await PageAsync(slug)).QuerySelectorAll("[data-follow]"));

    [Theory]
    [InlineData(41L, "a cadeia não confere a partir do evento 41. Nada sai deste domínio.")]
    [InlineData(null, "a cadeia não confere. Nada sai deste domínio.")]
    public async Task BrokenChainIsToldWithItsFirstEventWhenItIsKnown(long? brokenAt, string told)
    {
        var given = Producing(OpenRun, new ReleaseProgressNote(ExportRunCheck.Chain) { IsPutOff = true }, brokenAt: brokenAt);
        given[nameof(ReleaseProductionScreen.IsChainBroken)] = true;

        Assert.Contains(told, NoticeOf(await PageAsync(given)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, ExportRequestStanding.Approved, true)]
    [InlineData(false, ExportRequestStanding.Approved, false)]
    [InlineData(true, ExportRequestStanding.Expired, false)]
    public async Task OnlyWhoAskedIsOfferedToProduceAndOnlyWhileTheApprovalHolds(bool isOwn, ExportRequestStanding standing, bool offered)
    {
        var page = await PageAsync(Producing(null, isOwn: isOwn, request: Approved with { Standing = standing }));

        Assert.Equal(offered ? "/exportacoes/12/produzir" : null, page.QuerySelector("form")?.GetAttribute("action"));
    }

    [Fact]
    public async Task StoppedProductionIsSentAgainAndASetThatIsRefusedIsNot()
    {
        var again = await PageAsync(Producing(StoppedAt(ExportRunCheck.Seal)));
        var refused = await PageAsync(Producing(StoppedAt(ExportRunCheck.Reports), now: View(Standing with { OpenReports = 1 })));

        Assert.Equal("Produzir de novo", again.GetElementById("produzir")!.TextContent.Trim());
        Assert.Null(refused.GetElementById("produzir"));
    }

    [Theory]
    [InlineData(ExportRequestStanding.Waiting, false)]
    [InlineData(ExportRequestStanding.Refused, false)]
    [InlineData(ExportRequestStanding.Approved, true)]
    [InlineData(ExportRequestStanding.Expired, true)]
    public async Task RequestLeadsToItsProductionOnceItWasApproved(ExportRequestStanding standing, bool leads)
    {
        var request = Refused with { Standing = standing, ValidUntil = Approved.ValidUntil };

        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Deciding(new ReleaseDecision(request, View(Standing)), isOwn: true));

        Assert.Equal(leads ? "/exportacoes/12" : null, page.GetElementById("producao")?.GetAttribute("href"));
    }

    private static Task<IHtmlDocument> PageAsync(string slug) => PageAsync(Productions[slug]);

    private static Task<IHtmlDocument> PageAsync(IDictionary<string, object?> given) => ScreenPattern.DocumentAsync(typeof(ReleaseProductionScreen), given);

    private static string SaidBy(IHtmlDocument page) => page.GetElementById("producao-andamento")!.TextContent;

    private static string NoticeOf(IHtmlDocument page) => Assert.Single(page.QuerySelectorAll(".notice")).TextContent;
}
