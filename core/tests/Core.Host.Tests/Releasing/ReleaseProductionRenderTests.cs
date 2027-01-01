using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Residue;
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
    [InlineData(ExportRunCheck.Opinion, "Parecer", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Reports, "Relatos abertos", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Labels, "Categorias", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Condition, "Condição de uso", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Floors, "Mínimos", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Shift, "Datas deslocadas", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Residue, "Dado pessoal", "nenhum achado está guardado. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    [InlineData(ExportRunCheck.Cases, "Frases de conferência", "esta conferência não pôde ser feita ou já não impede. Quem fez o pedido pode produzir de novo; se repetir, fale com a Administração técnica.")]
    public async Task StopIsNamedAndExplainedEvenAfterTheServerStartedAgain(ExportRunCheck stop, string name, string reason)
    {
        var page = await PageAsync(Producing(StoppedAt(stop)));

        Assert.Equal($"A produção parou em: {name}.", SaidBy(page));
        Assert.Contains(reason, NoticeOf(page), StringComparison.Ordinal);
        Assert.Equal([name], ScreenPattern.RowsOf(page).Where(row => row[1] == Failed).Select(row => row[0]));
        Assert.Equal(["Ver o pedido"], page.QuerySelectorAll("a").Select(link => link.TextContent.Trim()));
    }

    /// <summary>The approval in each way of no longer holding, by what the page of the request is told of it.</summary>
    private static IReadOnlyDictionary<string, ReleaseDecision> Lost { get; } = new Dictionary<string, ReleaseDecision>(StringComparer.Ordinal)
    {
        ["vencida"] = new(Approved with { Standing = ExportRequestStanding.Expired }, View(Standing)),
        ["mudou"] = new(Approved, View(Emptied)),
        ["impedida"] = new(Approved, View(Unmended)),
        ["nao-medida"] = new(Approved, null)
    };

    // The button is gone and the database refuses it, so no words may send anybody to produce.
    [Theory]
    [InlineData("vencida")]
    [InlineData("mudou")]
    [InlineData("impedida")]
    [InlineData("nao-medida")]
    public async Task StopOverAnApprovalThatDoesNotHoldLeadsToTheRequestAndNeverToProducing(string lost)
    {
        foreach (var stop in Enum.GetValues<ExportRunCheck>())
        {
            var page = await PageAsync(Losing(lost, stop));

            AssertLedToTheRequest(page, stop == ExportRunCheck.Request && lost is ("vencida" or "mudou") ? "Faça outro pedido." : "veja no pedido o que fazer.");
        }
    }

    [Theory]
    [InlineData("vencida")]
    [InlineData("mudou")]
    [InlineData("impedida")]
    [InlineData("nao-medida")]
    public async Task StopStillKnownToTheServerIsToldWithTheApprovalThatDoesNotHold(string lost)
    {
        (ReleaseProgressNote Note, string Told)[] known =
        [
            (new(ExportRunCheck.Seal) { IsUnsealed = true }, "o selo não chegou ao destino configurado"),
            (new(ExportRunCheck.Seal) { View = View(Standing) }, "falta guardar um selo depois da aprovação."),
            (new(ExportRunCheck.Request), "esta conferência não pôde ser feita"),
            (new(ExportRunCheck.Reports) { View = View(Standing with { OpenReports = 2 }) }, "algo impede a saída. Nada foi produzido."),
            (new(ExportRunCheck.Residue) { Unchecked = 1 }, "há registros que não puderam ser conferidos"),
            (new(ExportRunCheck.Cases) { View = View(Standing) }, "esta conferência não pôde ser feita")
        ];

        foreach (var (note, told) in known.Where(one => one.Note.At != ExportRunCheck.Request || lost is "impedida" or "nao-medida"))
        {
            var given = Losing(lost, note.At);
            given[nameof(ReleaseProductionScreen.Note)] = note;

            var page = await PageAsync(given);

            Assert.Contains(told, NoticeOf(page), StringComparison.Ordinal);
            AssertLedToTheRequest(page, "veja no pedido o que fazer.");
        }
    }

    [Fact]
    public async Task ResidueThatStoppedIsStillNamedOverAnApprovalThatDoesNotHold() =>
        Assert.EndsWith(
            "a busca por dado pessoal parou a produção, e nenhum achado está guardado. A aprovação não vale agora: veja no pedido o que fazer.",
            NoticeOf(await PageAsync(Losing("vencida", ExportRunCheck.Residue))).Trim(),
            StringComparison.Ordinal);

    [Theory]
    [InlineData("vencida", "Aprovação vencida em 27/12/2026")]
    [InlineData("mudou", "Aprovação sem validade")]
    [InlineData("impedida", "Aprovado, mas impedido agora")]
    [InlineData("nao-medida", "Aprovado, mas impedido agora")]
    public async Task StandingDoesNotSayApprovedBesideANoticeThatItDoesNotHold(string lost, string told) =>
        Assert.Equal(told, ScreenPattern.Read((await PageAsync(Losing(lost, ExportRunCheck.Opinion))).QuerySelector(".mark")!));

    // The set is not measured while the production is open, which is no reason to say that something stops it.
    [Fact]
    public async Task ApprovalOfAnOpenProductionIsNotToldAsStopped()
    {
        var given = Producing(OpenRun);
        given[nameof(ReleaseProductionScreen.Decision)] = new ReleaseDecision(Approved, null);

        Assert.Equal("Aprovado até 27/12/2026", ScreenPattern.Read((await PageAsync(given)).QuerySelector(".mark")!));
    }

    [Fact]
    public async Task ApprovalOfAProductionAlreadyMadeIsNotToldAsStopped() =>
        Assert.Equal("Aprovado até 27/12/2026", ScreenPattern.Read((await PageAsync(Producing(MadeRun, now: View(Unmended)))).QuerySelector(".mark")!));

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
    public async Task FindingLeadsToItsItemAndWhoMayReleaseItToItsConfirmation()
    {
        var page = await PageAsync("parou-dado-pessoal");

        Assert.Contains("há o que parece dado pessoal no que sairia. Quem aprovou libera o que não é.", NoticeOf(page), StringComparison.Ordinal);
        Assert.Contains(page.QuerySelectorAll("li a"), link => link.TextContent == "Item 1240");
        Assert.Equal(
            ["/exportacoes/12/liberar/7", "/exportacoes/12/liberar/8"],
            page.QuerySelectorAll("li a").Where(link => link.TextContent == "Não é dado pessoal").Select(link => link.GetAttribute("href")));
    }

    [Fact]
    public async Task WhoMayNotReleaseSeesEachKindOfAnItemOnceAndNoWayToReleaseIt()
    {
        var page = await StoppedByAsync(new KeptFindings([InItem, InItem with { Id = 9 }, OutsideThem], false));

        Assert.Equal(["Item 1240, forma de documento", "Fora dos itens, nome que a pseudonimização trocou"], page.QuerySelectorAll("li").Select(line => line.TextContent.Trim()));
        Assert.DoesNotContain(page.QuerySelectorAll("a"), link => link.GetAttribute("href")!.Contains("liberar", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "Não é dado pessoal")]
    public async Task FindingInTheManifestIsListedThereAndNotWithTheOthersOutsideTheItems(bool mayRelease, string way)
    {
        var page = await StoppedByAsync(new KeptFindings([InManifest, OutsideThem with { Place = OutsideThem.Place with { Kind = ResidueKind.Contact } }], mayRelease));

        var lines = page.QuerySelectorAll("li").Select(line => string.Join(' ', line.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToList();
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("No arquivo de descrição (manifesto.json), forma de contato", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("Fora dos itens, forma de contato", lines[1], StringComparison.Ordinal);
        Assert.All(lines, line => Assert.EndsWith(way, line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task FindingInAReadingOfAnItemIsListedOutsideTheItemsOnce()
    {
        var page = await StoppedByAsync(new KeptFindings([InReading, InReading with { Id = 11, Item = 1300 }], false));

        Assert.Equal("Fora dos itens, forma de documento", Assert.Single(page.QuerySelectorAll("li")).TextContent.Trim());
    }

    [Fact]
    public async Task WhoMayReleaseSeesEveryPlaceUpToSoManyAndThatThereAreMore()
    {
        KeptFinding[] found = [.. Enumerable.Range(1, ExportChecks.Shown + 1).Select(id => InItem with { Id = id })];

        var some = await StoppedByAsync(new KeptFindings(found[1..], true));
        var more = await StoppedByAsync(new KeptFindings(found, true));

        Assert.Equal((ExportChecks.Shown, ExportChecks.Shown), (some.QuerySelectorAll("li").Length, more.QuerySelectorAll("li").Length));
        Assert.DoesNotContain("Há mais além destes.", some.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Há mais além destes.", more.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProductionThatStoppedBeforeTheAuditDoesNotTellWhatAnotherOneFound(bool isReleased)
    {
        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Residue), new ReleaseProgressNote(ExportRunCheck.Residue), kept: new KeptFindings([InItem with { IsReleased = isReleased }], true)));

        Assert.Contains("esta conferência não pôde ser feita", NoticeOf(page), StringComparison.Ordinal);
        Assert.DoesNotContain("Tudo foi liberado.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll("li"));
    }

    [Fact]
    public async Task RecordThatWasNotCheckedIsToldBesideWhatIsStillToBeReleased()
    {
        var note = new ReleaseProgressNote(ExportRunCheck.Residue) { Unchecked = 2, Unanswered = 3 };

        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Residue), note, kept: new KeptFindings([InItem], true)));

        Assert.Contains("Quem aprovou libera o que não é.", NoticeOf(page), StringComparison.Ordinal);
        Assert.EndsWith("Também há registros que não puderam ser conferidos: fale com a Administração técnica.", NoticeOf(page).Trim(), StringComparison.Ordinal);
        Assert.Single(page.QuerySelectorAll("li"));
    }

    [Fact]
    public async Task WhatIsLostWhenTheServerStartsAgainIsToldOnlyThen()
    {
        ExportRunStanding[] audited = [StoppedAt(ExportRunCheck.Residue), StoppedAt(ExportRunCheck.Cases), MadeRun];

        var forgotten = await Task.WhenAll(audited.Select(run => PageAsync(Producing(run))));
        var known = await PageAsync(Producing(MadeRun, new ReleaseProgressNote(ExportRunCheck.Cases) { Unanswered = 3 }));
        var before = await PageAsync(Producing(StoppedAt(ExportRunCheck.Seal)));

        Assert.All(forgotten, page => Assert.Contains("se perdem quando o servidor reinicia", page.GetElementById("sem-detalhe")!.TextContent, StringComparison.Ordinal));
        Assert.All([known, before], page => Assert.Null(page.GetElementById("sem-detalhe")));
    }

    [Fact]
    public async Task DateAndHolidayAreToldEachByItsName()
    {
        var note = new ReleaseProgressNote(ExportRunCheck.Cases) { Warnings = [ResidueKind.Date, ResidueKind.Holiday], Unanswered = 3 };

        var page = await PageAsync(Producing(MadeRun, note));

        Assert.Equal("Também há o que só avisa e não impede: data, feriado ou evento.", page.GetElementById("avisos")!.TextContent);
    }

    [Fact]
    public async Task ReleasedFindingLeavesTheListAndTheLastOneSaysWhatComesNext()
    {
        var some = await StoppedByAsync(new KeptFindings([InItem with { IsReleased = true }, OutsideThem], true));
        var all = await StoppedByAsync(new KeptFindings([InItem with { IsReleased = true }], true));

        Assert.DoesNotContain("Item 1240", some.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Tudo foi liberado.", some.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains("Tudo foi liberado. Quem fez o pedido manda produzir de novo.", all.Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(all.QuerySelectorAll("li"));
    }

    [Fact]
    public async Task ReleaseJustMadeIsSaidBeforeWhatStillStopsTheProduction()
    {
        var given = Producing(StoppedAt(ExportRunCheck.Residue), kept: new KeptFindings([InItem with { IsReleased = true }, OutsideThem], true), isOwn: false);
        var before = await PageAsync(given);
        given[nameof(ReleaseProductionScreen.Released)] = true;

        var page = await PageAsync(given);

        var notices = page.QuerySelectorAll(".notice");
        Assert.Equal(["status", "alert"], notices.Select(notice => notice.GetAttribute("role")));
        Assert.EndsWith("trecho liberado.", notices[0].TextContent.Trim(), StringComparison.Ordinal);
        Assert.DoesNotContain("trecho liberado.", before.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindingUnderAnApprovalThatDoesNotHoldIsListedWithOneGuidanceAndNoWayToReleaseIt()
    {
        foreach (var lost in Lost.Keys)
        {
            var given = Losing(lost, ExportRunCheck.Residue);
            given[nameof(ReleaseProductionScreen.Kept)] = new KeptFindings([InItem], true);

            var page = await PageAsync(given);

            Assert.EndsWith("há o que parece dado pessoal no que sairia, e a aprovação não vale agora: veja no pedido o que fazer.", NoticeOf(page).Trim(), StringComparison.Ordinal);
            AssertLedToTheRequest(page, "veja no pedido o que fazer.");
            Assert.Equal("Item 1240, forma de documento", Assert.Single(page.QuerySelectorAll("li")).TextContent.Trim());
        }
    }

    [Fact]
    public async Task RecordThatWasNotCheckedIsToldWhenEverythingFoundWasReleased()
    {
        var page = await PageAsync(Producing(StoppedAt(ExportRunCheck.Residue), new ReleaseProgressNote(ExportRunCheck.Residue) { Unchecked = 1, Unanswered = 3 }, kept: new KeptFindings([InItem with { IsReleased = true }], true)));

        Assert.Contains("há registros que não puderam ser conferidos", NoticeOf(page), StringComparison.Ordinal);
        Assert.DoesNotContain("Tudo foi liberado.", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EverythingReleasedUnderAnApprovalThatDoesNotHoldSendsNobodyToProduce()
    {
        var given = Losing("vencida", ExportRunCheck.Residue);
        given[nameof(ReleaseProductionScreen.Kept)] = new KeptFindings([InItem with { IsReleased = true }], false);

        Assert.DoesNotContain("Tudo foi liberado.", (await PageAsync(given)).Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("parou-dado-pessoal")]
    [InlineData("produzida")]
    public async Task WhatOnlyWarnsIsToldByItsKindWithoutSayingHowMany(string slug)
    {
        var told = (await PageAsync(slug)).GetElementById("avisos")!.TextContent;

        Assert.Equal("Também há o que só avisa e não impede: palavra que parece nome, ano.", told);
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

    [Theory]
    [InlineData(false, "Nada foi produzido ainda.")]
    [InlineData(true, "A produção espera.")]
    public async Task TamperingToDecideOnIsToldWithTheWayToTheDecisionAndNothingIsProduced(bool isOpen, string said)
    {
        var given = Producing(isOpen ? OpenRun : null);
        given[nameof(ReleaseProductionScreen.IsTampered)] = true;

        var page = await PageAsync(given);

        Assert.Equal(said, SaidBy(page));
        Assert.Equal(ScreenPaths.TamperingDecision, page.QuerySelector("[role=alert] a")!.GetAttribute("href"));
        Assert.Null(page.GetElementById("produzir"));
        Assert.Empty(page.QuerySelectorAll("[data-follow]"));
    }

    [Fact]
    public async Task TamperingToDecideOnIsToldTogetherWithWhatWasFound()
    {
        var given = Producing(StoppedAt(ExportRunCheck.Residue), kept: new KeptFindings([InItem], true));
        given[nameof(ReleaseProductionScreen.IsTampered)] = true;

        var page = await PageAsync(given);

        Assert.Collection(
            page.QuerySelectorAll("[role=alert]"),
            tampering => Assert.Equal(ScreenPaths.TamperingDecision, tampering.QuerySelector("a")!.GetAttribute("href")),
            found => Assert.Contains("há o que parece dado pessoal no que sairia.", found.TextContent, StringComparison.Ordinal));
        Assert.NotNull(Assert.Single(page.QuerySelectorAll("li")).QuerySelector($"[href='{ScreenPaths.ReleaseFindingOf(12, InItem.Id)}']"));
        Assert.Null(page.GetElementById("produzir"));
    }

    [Fact]
    public async Task NobodyIsToldToProduceAgainWhileATamperingWaits()
    {
        foreach (var stop in Enum.GetValues<ExportRunCheck>())
        {
            var given = Producing(StoppedAt(stop), kept: new KeptFindings([InItem with { IsReleased = true }], true));
            given[nameof(ReleaseProductionScreen.IsTampered)] = true;

            Assert.DoesNotContain("produzir de novo", (await PageAsync(given)).Body!.TextContent, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task EverythingReleasedWhileATamperingWaitsSaysWhatIsWaitedFor()
    {
        var given = Producing(StoppedAt(ExportRunCheck.Residue), kept: new KeptFindings([InItem with { IsReleased = true }], true));
        given[nameof(ReleaseProductionScreen.IsTampered)] = true;

        var said = (await PageAsync(given)).Body!.TextContent;

        Assert.Contains("Espera-se a decisão da Curadoria sobre a adulteração", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Quem aprovou libera", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChainThatDoesNotHoldIsToldBeforeTheTampering()
    {
        var given = Producing(OpenRun, brokenAt: 41);
        given[nameof(ReleaseProductionScreen.IsTampered)] = true;

        Assert.Contains("a cadeia não confere a partir do evento 41.", NoticeOf(await PageAsync(given)), StringComparison.Ordinal);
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

    [Fact]
    public async Task ProductionSentTooSoonSaysHowLongToWaitBesideWhatStoppedTheLast()
    {
        var page = await PageAsync("parou-cedo");

        var notices = page.QuerySelectorAll(".notice");
        Assert.Equal(["status", "alert"], notices.Select(notice => notice.GetAttribute("role")));
        Assert.EndsWith(
            "Você mandou produzir há 18 segundos. Tente de novo em 42 segundos. O pedido anterior conta mesmo se a página dele não chegou a abrir.", notices[0].TextContent.TrimEnd(), StringComparison.Ordinal);
        Assert.NotNull(page.GetElementById("produzir"));
    }

    // With no button to produce, there is nothing to try again.
    [Theory]
    [InlineData("produzida")]
    [InlineData("parou-aprovacao-reinicio")]
    public async Task ProductionThatIsNotOfferedAgainSaysNoWait(string slug)
    {
        var page = await PageAsync(new Dictionary<string, object?>(Productions[slug]) { [nameof(ReleaseProductionScreen.Wait)] = 42 });

        Assert.Null(page.GetElementById("produzir"));
        Assert.DoesNotContain("Tente de novo em", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionAlreadyOpenIsFollowedWithoutSayingToTryAgain()
    {
        var page = await PageAsync(new Dictionary<string, object?>(Productions["produzindo"]) { [nameof(ReleaseProductionScreen.Wait)] = 42 });

        Assert.Empty(page.QuerySelectorAll(".notice"));
        Assert.True(page.GetElementById("producao")!.HasAttribute("data-follow"));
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

    private static Task<IHtmlDocument> StoppedByAsync(KeptFindings kept) => PageAsync(Producing(StoppedAt(ExportRunCheck.Residue), kept: kept));

    private static Task<IHtmlDocument> PageAsync(string slug) => PageAsync(Productions[slug]);

    private static Task<IHtmlDocument> PageAsync(IDictionary<string, object?> given) => ScreenPattern.DocumentAsync(typeof(ReleaseProductionScreen), given);

    /// <summary>A production the check given stopped, over an approval that does not hold.</summary>
    private static Dictionary<string, object?> Losing(string lost, ExportRunCheck stop)
    {
        var given = Producing(StoppedAt(stop));
        given[nameof(ReleaseProductionScreen.Decision)] = Lost[lost];
        return given;
    }

    private static void AssertLedToTheRequest(IHtmlDocument page, string told)
    {
        Assert.EndsWith(told, NoticeOf(page).Trim(), StringComparison.Ordinal);
        Assert.DoesNotContain("de novo", NoticeOf(page), StringComparison.OrdinalIgnoreCase);
        Assert.Null(page.GetElementById("produzir"));
        Assert.NotNull(page.GetElementById("pedido"));
    }

    private static string SaidBy(IHtmlDocument page) => page.GetElementById("producao-andamento")!.TextContent;

    private static string NoticeOf(IHtmlDocument page) => Assert.Single(page.QuerySelectorAll(".notice")).TextContent;
}
