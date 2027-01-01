using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Tests.Releasing;

/// <summary>What the list of the requests to export says of the check of each one: which item to correct and why, never what was found nor how many there are.</summary>
public sealed class ReleaseCheckNoteRenderTests
{
    [Theory]
    [InlineData(null, "Conferindo", "Atualize a página para ver o resultado.")]
    [InlineData(ExportCheckOutcome.Clear, "Nada que a produção barre", null)]
    [InlineData(ExportCheckOutcome.Changed, "O pedido não vale mais", "Já não é o que foi pedido, ou algo passou a impedir. Peça de novo: o pedido novo mostra o que resolver antes.")]
    [InlineData(ExportCheckOutcome.Unread, "Não pôde ser conferido", "Peça de novo. Se repetir, fale com a Administração técnica.")]
    public async Task EachResultHasItsWordsAndWhatToDo(ExportCheckOutcome? outcome, string state, string? next)
    {
        var note = await NoteAsync(outcome);

        Assert.Equal(state, ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal(next is null ? [] : [next], note.QuerySelectorAll("p").Select(TextOf));
        Assert.Empty(note.QuerySelectorAll("li, a"));
    }

    public static TheoryData<string, string, string> WhatAskingAgainDoesNotMend() => new()
    {
        { "relato", "Há relato de dado pessoal aberto. Decida em Relatos de dado pessoal.", ScreenPaths.Reports },
        { "retido", "Há texto retido, à espera de nova sanitização. Reexecute em Sanitização.", ScreenPaths.Rerun },
        { "parecer", "O parecer ficou desatualizado. A Avaliação emite outro em Parecer.", ScreenPaths.Opinion }
    };

    [Theory]
    [MemberData(nameof(WhatAskingAgainDoesNotMend))]
    public async Task WhatAskingAgainDoesNotMendIsToldApartWithWhereItIsMended(string reason, string told, string where)
    {
        var note = await ChangedAsync(ReleaseCase.View(StoppedBy(reason)));

        Assert.Equal("Algo impede a saída", ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal([told, "Este pedido não volta a valer: depois de resolver, peça de novo."], note.QuerySelectorAll("p").Select(TextOf));
        Assert.Equal([where], note.QuerySelectorAll("a").Select(link => link.GetAttribute("href")));
    }

    [Fact]
    public async Task EveryReasonIsToldAndNoneTellsHowMany()
    {
        var note = await ChangedAsync(ReleaseCase.View(ReleaseCase.Unmended));

        Assert.Equal(
            [ScreenPaths.Reports, ScreenPaths.Rerun, ScreenPaths.Opinion],
            note.QuerySelectorAll("a").Select(link => link.GetAttribute("href")));
        Assert.DoesNotContain(note.TextContent, char.IsDigit);
    }

    // Another set may be stopped too: both are told, or whoever asks again finds the reason only then.
    [Fact]
    public async Task SetThatIsAnotherIsSaidToBeSoWithWhatStopsItBesides()
    {
        var note = await ChangedAsync(ReleaseCase.View(ReleaseCase.Emptied));

        Assert.Equal("O conjunto mudou", ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal([ScreenPaths.Opinion], note.QuerySelectorAll("a").Select(link => link.GetAttribute("href")));
    }

    // An item still to be decided leaves nothing to compare the set by.
    [Fact]
    public async Task SetThatCannotBeComparedIsNotSaidToBeAnother()
    {
        var note = await ChangedAsync(ReleaseCase.View(ReleaseCase.Waiting));

        Assert.Equal("Algo impede a saída", ScreenPattern.Read(note.QuerySelector(".mark")!));
    }

    [Fact]
    public async Task SetThatIsTheOneAskedForAgainIsNotSaidToBeAnother()
    {
        var note = await ChangedAsync(ReleaseCase.View(ReleaseCase.Standing));

        Assert.Equal("Algo impediu a saída", ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal(["O conjunto é o que foi pedido, mas este pedido não volta a valer. Peça de novo."], note.QuerySelectorAll("p").Select(TextOf));
    }

    // Nobody can give the opinion that is missing: telling to wait for it would lead nowhere.
    [Fact]
    public async Task OutdatedOpinionOfACampaignThatIsNoLongerTheLastIsNotSentToTheEvaluation()
    {
        var note = await ChangedAsync(ReleaseCase.Superseded(StoppedBy("parecer")));

        Assert.Equal([$"O parecer ficou desatualizado. {ReleaseObstacles.Superseded}"], note.QuerySelectorAll("p").Select(TextOf));
        Assert.Empty(note.QuerySelectorAll("a"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoDecidesOnARequestThatChangedIsToldToRefuseItWhateverTheReason(bool isMeasured)
    {
        var request = ReleaseCase.Asked with { Check = ExportCheckOutcome.Changed };
        var now = isMeasured ? ReleaseCase.View(StoppedBy("relato")) : null;
        var list = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), ReleaseCase.Listing(new ExportPage([], 0), new ExportPage([request], 1), now: now));
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), ReleaseCase.Deciding(new ReleaseDecision(request, now), ReleaseCase.Opened));

        Assert.All([list, page], document =>
        {
            Assert.Contains("Cabe recusar; quem pediu faz outro pedido.", document.Body!.TextContent, StringComparison.Ordinal);
            Assert.Equal(isMeasured, document.Body.TextContent.Contains("Há relato de dado pessoal aberto.", StringComparison.Ordinal));
            Assert.DoesNotContain("peça de novo", document.Body.TextContent, StringComparison.OrdinalIgnoreCase);
        });
    }

    // The list does not select the set of an approved request again, so it says the deadline and not that the approval holds.
    [Fact]
    public async Task ApprovedRequestIsNotSaidToHoldByTheList()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), ReleaseCase.Listing(new ExportPage([ReleaseCase.Approved], 1)));

        var standing = Assert.Single(page.QuerySelectorAll("td[data-header='Situação']"));
        Assert.Equal("Aprovado", ScreenPattern.Read(standing.QuerySelector(".mark")!));
        Assert.Equal(["Vence em 27/12/2026, ou antes se o conjunto mudar. Abra o pedido para ver se ainda vale."], standing.QuerySelectorAll("p").Select(TextOf));
    }

    // Who decides cannot ask again: the request is of another person.
    [Fact]
    public async Task WhoDecidesOnARequestThatWasNotCheckedIsToldToRefuseIt()
    {
        var request = ReleaseCase.Asked with { Check = ExportCheckOutcome.Unread };
        var list = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), ReleaseCase.Listing(new ExportPage([], 0), new ExportPage([request], 1)));
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), ReleaseCase.Deciding(new ReleaseDecision(request, ReleaseCase.View(ReleaseCase.Standing)), ReleaseCase.Opened));

        Assert.Equal(["Cabe recusar; quem pediu faz outro pedido."], list.QuerySelectorAll("td[data-header='Conferência'] p").Select(TextOf));
        Assert.Contains("Cabe recusar; quem pediu faz outro pedido.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.All([list, page], document => Assert.DoesNotContain("Peça de novo", document.Body!.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task FindingLeadsToItsItemAndTellsTheKind()
    {
        var note = await NoteAsync(
            ExportCheckOutcome.Blocked,
            new ListedFinding(1240, ResidueKind.Document, false),
            new ListedFinding(1240, ResidueKind.Contact, false),
            new ListedFinding(1300, ResidueKind.MapName, false),
            new ListedFinding(null, ResidueKind.Contact, false));

        Assert.Equal("A produção vai barrar", ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal(
            ["Item 1240, forma de documento", "Item 1240, forma de contato", "Item 1300, nome que a pseudonimização trocou", "Fora dos itens, forma de contato"],
            note.QuerySelectorAll("li").Select(TextOf));
        Assert.Equal(
            [ScreenPaths.CollectionItemOf(1240), ScreenPaths.CollectionItemOf(1240), ScreenPaths.CollectionItemOf(1300)],
            note.QuerySelectorAll("li a").Select(link => link.GetAttribute("href")));
        Assert.Equal(["Corrija os itens e peça de novo: este pedido não muda."], note.QuerySelectorAll("p").Select(TextOf));
    }

    // What the check found may have been released since, and only the production tells.
    [Theory]
    [InlineData("aberta")]
    [InlineData("parada")]
    [InlineData("pronta")]
    public async Task FindingOfARequestAlreadySentToBeProducedLeadsToTheProduction(string production)
    {
        var run = production switch
        {
            "aberta" => ReleaseCase.OpenRun,
            "parada" => ReleaseCase.StoppedAt(ExportRunCheck.Residue),
            _ => ReleaseCase.Delivered.Run
        };

        var note = await NoteAsync(ReleaseCase.Stopped with { Standing = ExportRequestStanding.Approved, Run = run }, now: null);

        Assert.Equal("A conferência achou itens", ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal("Item 1240, forma de documento", TextOf(Assert.Single(note.QuerySelectorAll("li"))));
        Assert.Equal(["A produção já começou: o que vale agora está nela."], note.QuerySelectorAll("p").Select(TextOf));
    }

    [Fact]
    public async Task ItemEmptiedSinceIsSaidOnceWithoutItsNumberNorItsKind()
    {
        var note = await NoteAsync(ExportCheckOutcome.Blocked, new ListedFinding(null, ResidueKind.Document, true), new ListedFinding(null, ResidueKind.Contact, true));

        Assert.Equal(["Item que saiu do acervo depois da conferência"], note.QuerySelectorAll("li").Select(TextOf));
        Assert.Empty(note.QuerySelectorAll("a"));
    }

    [Theory]
    [InlineData(ExportChecks.Shown, false)]
    [InlineData(ExportChecks.Shown + 1, true)]
    public async Task OnlyTheFirstAreShownAndTheRestIsSaid(int found, bool isMore)
    {
        var note = await NoteAsync(ExportCheckOutcome.Blocked, Numbered(found));

        Assert.Equal(ExportChecks.Shown, note.QuerySelectorAll("li").Length);
        Assert.Equal(isMore, note.QuerySelectorAll("p").Select(TextOf).Contains("Há mais além destes."));
    }

    [Fact]
    public async Task TwoReadingsThatDifferOnlyInHowManyThereAreReadTheSame()
    {
        var (few, many) = (await NoteAsync(ExportCheckOutcome.Blocked, Numbered(ExportChecks.Shown + 1)), await NoteAsync(ExportCheckOutcome.Blocked, Numbered(ExportChecks.Shown + 30)));

        Assert.Equal(few.InnerHtml, many.InnerHtml);
    }

    private static ListedFinding[] Numbered(int found) => [.. Enumerable.Range(1, found).Select(item => new ListedFinding(item, ResidueKind.Document, false))];

    private static ExportStanding StoppedBy(string reason) => reason switch
    {
        "relato" => ReleaseCase.Standing with { OpenReports = 2 },
        "retido" => ReleaseCase.Standing with { HeldTexts = 3 },
        _ => ReleaseCase.Standing with { Opinion = OpinionStanding.Outdated }
    };

    private static Task<IElement> NoteAsync(ExportCheckOutcome? outcome, params ListedFinding[] findings) => NoteAsync(ReleaseCase.Asked with { Check = outcome, Findings = findings }, now: null);

    private static async Task<IElement> NoteAsync(AskedExport request, ReleaseView? now)
    {
        IHtmlDocument page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), ReleaseCase.Listing(new ExportPage([request], 1), now: now));
        return Assert.Single(page.QuerySelectorAll("td[data-header='Conferência']"));
    }

    private static Task<IElement> ChangedAsync(ReleaseView now) => NoteAsync(ReleaseCase.Asked with { Check = ExportCheckOutcome.Changed }, now);

    private static string TextOf(IElement element) => element.TextContent.Trim();
}
