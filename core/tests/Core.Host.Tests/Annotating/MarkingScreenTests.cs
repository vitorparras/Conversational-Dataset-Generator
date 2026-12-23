using AngleSharp.Html.Dom;
using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;

namespace Core.Host.Tests.Annotating;

/// <summary>What the screen of annotation offers beside the text as the server renders it, before any route: the report stays while an item of the block has text, even with the one to annotate emptied.</summary>
public sealed class MarkingScreenTests
{
    private static readonly Taxonomy Synthetic = new("ensaio-1", [new("zqx-cat-a", "Categoria ZQX A", "Definição zqx a.", [], [], "1")], [], [new("fora-da-taxonomia", "Motivo ZQX de fora")]);

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ReportIsOfferedOnceWhileAnItemOfTheBlockHasText(bool targetEmptied, bool annotates)
    {
        var page = await ScreenAsync(new(7, null, null, targetEmptied), new(8, null, null, Emptied: false));

        var report = Assert.Single(page.QuerySelectorAll("button[id=relatar]"));
        Assert.Equal((ReportOpening.FormId, ReportRegion.OpenAct), (report.GetAttribute("form"), report.GetAttribute("value")));
        Assert.NotNull(page.QuerySelector($"form[id={ReportOpening.FormId}]"));
        Assert.Equal(annotates, page.GetElementById("gravar") is not null);
    }

    [Fact]
    public async Task ReportIsNotOfferedWhenOnlyAnotherBlockHasText()
    {
        var emptied = Enumerable.Range(7, MaterialBlocks.Size).Select(item => new MaterialPart(item, null, null, Emptied: true));

        var page = await ScreenAsync([.. emptied, new(900, null, null, Emptied: false)]);

        Assert.Null(page.GetElementById("relatar"));
    }

    [Fact]
    public async Task ReportIsNotOfferedWithoutTheFormItIsSentWith()
    {
        var page = await ScreenOfAsync(form: null, new(7, null, null, Emptied: true), new(8, null, null, Emptied: false));

        Assert.Null(page.GetElementById("relatar"));
    }

    [Fact]
    public async Task ItemThatIsNotOfThePersonSaysItIsOnlyRead()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(MaterialText), new Dictionary<string, object?>
        {
            [nameof(MaterialText.Shown)] = new MaterialText.View(7, null, [new(7, null, null, Emptied: false), new(8, null, null, Emptied: false), new(9, null, null, Emptied: false)], 1) { ReadOnly = [9] },
        });

        Assert.Equal([false, false, true], page.QuerySelectorAll(".paged-list > li").Select(item => item.TextContent.Contains(MaterialText.OnlyRead, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task OnlyTheItemToAnnotateStandsOutInTheText()
    {
        var page = await ScreenAsync(new(6, null, null, Emptied: false), new(7, null, null, Emptied: false), new(8, null, null, Emptied: false));

        Assert.Equal([false, true, false], page.QuerySelectorAll(".paged-list > li").Select(item => item.ClassList.Contains("paged-list__alvo")));
    }

    [Fact]
    public async Task ScopeIsAnnouncedWhenItChanges()
    {
        var page = await ScreenPattern.DocumentAsync(
            typeof(ScopeNote), new Dictionary<string, object?> { [nameof(ScopeNote.Shown)] = new ScopeNote.View(new ReadingScope(7, 10, NeighbourRead: false, ItemsRead: 4), 1, 6) });

        Assert.Equal($"Escopo da anotação: bloco 1, {ScopeNote.NeighbourUnread}, 4 de 6 itens lidos.", Assert.Single(page.QuerySelectorAll($"#{ScopeNote.Id}[role=status]")).TextContent);
    }

    private static Task<IHtmlDocument> ScreenAsync(params MaterialPart[] parts) =>
        ScreenOfAsync(new MarkingForm.View(7, Synthetic, "zqx-abertura"), parts);

    private static Task<IHtmlDocument> ScreenOfAsync(MarkingForm.View? form, params MaterialPart[] parts) =>
        ScreenPattern.DocumentAsync(typeof(MarkingScreen), new Dictionary<string, object?>
        {
            [nameof(MarkingScreen.View)] = new MaterialText.View(7, null, parts, 1),
            [nameof(MarkingScreen.Form)] = form,
        });
}
