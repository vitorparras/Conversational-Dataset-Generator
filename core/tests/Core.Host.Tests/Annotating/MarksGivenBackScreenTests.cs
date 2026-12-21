using Core.Annotation;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotating;

/// <summary>What the person marked in a form of an earlier campaign, given back by the labels of the taxonomy when the open one did not give them the item.</summary>
public sealed class MarksGivenBackScreenTests
{
    private static readonly Taxonomy Synthetic = new(
        "ensaio-1",
        [new("zqx-cat-a", "Categoria ZQX A", "Definição zqx a.", [], [], "1"), new("zqx-cat-b", "Categoria ZQX B", "Definição zqx b.", [], [], "2")],
        [new("zqx-eixo", "Eixo ZQX", [new("baixo", "Valor ZQX baixo"), new("alto", "Valor ZQX alto")])],
        [new("contexto-insuficiente", "Motivo ZQX do contexto")]);

    [Fact]
    public async Task EverythingMarkedIsListedByItsLabel()
    {
        var facts = await FactsAsync(new(["zqx-cat-b"], "zqx-cat-b", new Dictionary<string, string> { ["zqx-eixo"] = "alto" }) { Support = AnnotationSupport.LinesOf([new AnnotationSupport(7, 0, 0, 4, 1)]) });

        Assert.Equal(["Item 7", "Categoria ZQX B", "Categoria ZQX B", "Valor ZQX alto", "1 trecho"], facts);
    }

    [Fact]
    public async Task IncompleteMarksOfTheWholeMaterialAreListedAsTheyWere()
    {
        var facts = await FactsAsync(new(["zqx-cat-a", "zqx-cat-b"], MarkingForm.Tie, new Dictionary<string, string>()) { Whole = true, Undecided = true, Reason = "contexto-insuficiente" });

        Assert.Equal(["Material inteiro", "Motivo ZQX do contexto", "Categoria ZQX A; Categoria ZQX B", "Empate entre as marcadas"], facts);
    }

    [Fact]
    public async Task PageTakesTheFocusToWhatWasMarkedAndOffersNothingToRecord()
    {
        var page = await PageAsync(MarkingForm.Marked.Nothing);

        Assert.Equal("H2", Assert.Single(page.QuerySelectorAll("[autofocus]")).TagName);
        Assert.Empty(page.QuerySelectorAll("form"));
    }

    private static async Task<IEnumerable<string>> FactsAsync(MarkingForm.Marked given) => (await PageAsync(given)).QuerySelectorAll("dd").Select(fact => fact.TextContent);

    private static Task<AngleSharp.Html.Dom.IHtmlDocument> PageAsync(MarkingForm.Marked given) => ScreenPattern.DocumentAsync(
        typeof(MarksGivenBackScreen), new Dictionary<string, object?> { [nameof(MarksGivenBackScreen.Shown)] = new MarkingForm.View(7, Synthetic, "zqx-abertura") { Given = given } });
}
