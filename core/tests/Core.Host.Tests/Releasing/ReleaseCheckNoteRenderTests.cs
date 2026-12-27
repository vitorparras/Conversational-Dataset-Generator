using AngleSharp.Dom;
using AngleSharp.Html.Dom;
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
    [InlineData(ExportCheckOutcome.Changed, "O conjunto mudou", "Já não é o que foi pedido, ou algo passou a impedir. O pedido novo mostra o que resolver antes.")]
    [InlineData(ExportCheckOutcome.Unread, "Não pôde ser conferido", "Peça de novo. Se repetir, fale com a Administração técnica.")]
    public async Task EachResultHasItsWordsAndWhatToDo(ExportCheckOutcome? outcome, string state, string? next)
    {
        var note = await NoteAsync(outcome);

        Assert.Equal(state, ScreenPattern.Read(note.QuerySelector(".mark")!));
        Assert.Equal(next is null ? [] : [next], note.QuerySelectorAll("p").Select(TextOf));
        Assert.Empty(note.QuerySelectorAll("li, a"));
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
        Assert.Equal(new[] { 1240, 1240, 1300 }.Select(item => ScreenPaths.CollectionItemOf(item)), note.QuerySelectorAll("li a").Select(link => link.GetAttribute("href")));
        Assert.Equal(["Corrija os itens e peça de novo: este pedido não muda."], note.QuerySelectorAll("p").Select(TextOf));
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

    private static async Task<IElement> NoteAsync(ExportCheckOutcome? outcome, params ListedFinding[] findings)
    {
        var request = ReleaseCase.Asked with { Check = outcome, Findings = findings };
        IHtmlDocument page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), ReleaseCase.Listing(new ExportPage([request], 1)));
        return Assert.Single(page.QuerySelectorAll("td[data-header='Conferência']"));
    }

    private static string TextOf(IElement element) => element.TextContent.Trim();
}
