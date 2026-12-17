using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Annotation;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotating;

/// <summary>The support as the server renders it, before any route: the boxes over the pieces of the text, which belong to the form beside it, and the list of the form, where each one is removed.</summary>
public sealed class SupportScreenTests
{
    // The second sentence starts after a character of two UTF-16 units, so its limits hold only when they are read in code points.
    private const string Text = "zqx 😀 um. zqx dois.";

    private static readonly AnnotationSupport[] Pieces = [new(7, 0, 0, 19, 3), new(7, 1, 0, 9, 3), new(7, 2, 10, 19, 3)];

    private static readonly Taxonomy Synthetic = new("ensaio-1", [new("zqx-cat-a", "Categoria ZQX A", "Definição zqx a.", [], [], "1")], [], [new("fora-da-taxonomia", "Motivo ZQX de fora")]);

    [Fact]
    public async Task EachPieceHasABoxOfTheFormAndTheOneKeptComesMarked()
    {
        var page = await TextAsync(FormWith([Pieces[2]]), search: null);

        var boxes = Boxes(page);
        Assert.Equal(["7:0", "7:1", "7:2"], boxes.Select(box => box.Value));
        Assert.All(boxes, box => Assert.Equal(MarkingForm.FormId, box.GetAttribute("form")));
        Assert.Equal(["Apoio: Item inteiro", "Apoio: zqx 😀 um.", "Apoio: zqx dois."], boxes.Select(box => box.Closest("label")!.TextContent));
        Assert.Equal("7:2", Assert.Single(boxes, box => box.IsChecked).Value);
        Assert.Equal("7", Assert.IsAssignableFrom<IHtmlInputElement>(page.QuerySelector($"input[name={SupportList.SeenField}]")).Value);
    }

    [Fact]
    public async Task PieceKeptOfATextChangedSinceDoesNotComeMarked() =>
        Assert.DoesNotContain(Boxes(await TextAsync(FormWith([Pieces[2] with { Clearance = 2 }]), search: null)), box => box.IsChecked);

    [Fact]
    public async Task FindingOfTheSearchIsMarkedInsideItsPiece()
    {
        var page = await TextAsync(FormWith([]), search: "um. zqx");

        Assert.Equal(["um.", "zqx"], page.QuerySelectorAll("mark").Select(found => found.TextContent.Trim()));
    }

    [Fact]
    public async Task TextWithNoPieceToMarkStaysAsItIs()
    {
        var page = await TextAsync(new(7, Synthetic, "zqx-abertura"), search: null);

        Assert.Equal(Text, Assert.Single(page.QuerySelectorAll("blockquote.sample__text")).TextContent);
        Assert.Empty(page.QuerySelectorAll("input"));
    }

    [Fact]
    public async Task NoPieceMarkedSaysTheWholeIsTheSupport()
    {
        var list = List(await FormAsync(FormWith([])));

        Assert.Contains(SupportList.Whole, list.TextContent, StringComparison.Ordinal);
        Assert.Empty(list.QuerySelectorAll("button, li"));
    }

    [Fact]
    public async Task ListNamesEachPieceWithItsButtonAndSaysWhichNoLongerResolves()
    {
        var list = List(await FormAsync(FormWith([Pieces[0], Pieces[2]]) with { Unresolved = [Pieces[2]] }));

        var rows = list.QuerySelectorAll("li");
        Assert.Equal(["Tirar item 7, inteiro", "Tirar item 7, frase 2"], rows.Select(row => Assert.Single(row.QuerySelectorAll("button")).TextContent));
        Assert.Equal(["7:0", "7:2"], rows.Select(row => row.QuerySelector($"button[name={SupportList.RemoveField}]")!.GetAttribute("value")));
        Assert.Equal([false, true], rows.Select(row => row.TextContent.Contains(SupportList.Unresolved, StringComparison.Ordinal)));
    }

    // The first button of a form is the one the Enter key presses: it has to stay the one that records, and never one that removes.
    [Fact]
    public async Task FirstButtonOfTheFormStillRecords()
    {
        var page = await FormAsync(FormWith([Pieces[0]]));

        Assert.Equal(MarkingForm.RecordAct, page.QuerySelector("form button")!.GetAttribute("value"));
    }

    [Theory]
    [InlineData(MarkingForm.Problem.SupportChanged, "o texto de um apoio mudou")]
    [InlineData(MarkingForm.Problem.SupportOutside, "só vale para o material inteiro")]
    public async Task RefusalOfTheSupportIsSaidAndTakesTheFocus(MarkingForm.Problem problem, string said)
    {
        var page = await FormAsync(FormWith([Pieces[0]]) with { Refused = problem });

        Assert.Contains(said, page.QuerySelector(".notice")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("anotacao-titulo", Assert.Single(page.QuerySelectorAll("[autofocus]")).Id);
    }

    [Fact]
    public async Task RemovalTakesTheFocusToTheList() =>
        Assert.Equal(SupportList.HeadingId, Assert.Single((await FormAsync(FormWith([]) with { Removed = true })).QuerySelectorAll("[autofocus]")).Id);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyASendingThatEndedIsSaidNotKept(bool ended)
    {
        var form = FormWith([]) with { Unkept = ended };
        form.Read.Of(false).Unkept = true;

        var page = await ScreenPattern.DocumentAsync(typeof(MaterialText), new Dictionary<string, object?>
        {
            [nameof(MaterialText.Shown)] = new MaterialText.View(7, null, [], 1),
            [nameof(MaterialText.Form)] = form,
        });

        Assert.Equal(ended, page.Body!.TextContent.Contains(MaterialText.Unkept, StringComparison.Ordinal));
    }

    /// <summary>A form that showed the pieces of the item and has those given kept as its support.</summary>
    private static MarkingForm.View FormWith(AnnotationSupport[] kept)
    {
        var form = new MarkingForm.View(7, Synthetic, "zqx-abertura") { Given = MarkingForm.Marked.Nothing with { Support = AnnotationSupport.LinesOf(kept) } };
        form.Read.Show(7, Pieces);
        return form;
    }

    private static List<IHtmlInputElement> Boxes(IHtmlDocument page) => [.. page.QuerySelectorAll<IHtmlInputElement>($"input[type=checkbox][name={SupportList.Field}]")];

    private static IElement List(IHtmlDocument page) => Assert.IsAssignableFrom<IElement>(page.GetElementById(SupportList.RegionId));

    private static Task<IHtmlDocument> FormAsync(MarkingForm.View shown) =>
        ScreenPattern.DocumentAsync(typeof(MarkingForm), new Dictionary<string, object?> { [nameof(MarkingForm.Shown)] = shown });

    private static Task<IHtmlDocument> TextAsync(MarkingForm.View form, string? search) =>
        ScreenPattern.DocumentAsync(typeof(SupportedText), new Dictionary<string, object?>
        {
            [nameof(SupportedText.Item)] = 7L,
            [nameof(SupportedText.Text)] = Text,
            [nameof(SupportedText.Search)] = search,
            [nameof(SupportedText.Form)] = form,
        });
}
