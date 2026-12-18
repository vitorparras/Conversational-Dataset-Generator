using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// How much of the material one search opens: all of it up to the limit of texts, and past it the limit from the block open, with the screen saying which blocks were searched and how to
/// go on. What is counted is what the search opens, so neither an emptied item nor one the filter leaves out counts.
/// </summary>
public sealed class MaterialSearchTests
{
    private const string First = "PESSOA_00000001";

    private const string Second = "PESSOA_00000002";

    [Theory]
    [InlineData(200, 1, 1, 50)]
    [InlineData(200, 50, 1, 50)]
    [InlineData(201, 1, 1, 50)]
    [InlineData(201, 2, 2, 51)]
    [InlineData(201, 51, 51, 51)]
    public void SearchReachesTheWholeMaterialUpToTheLimitAndPastItTheLimitFromTheBlockOpen(int items, int block, int first, int last) =>
        Assert.Equal((first, last), MaterialBlocks.Reach(Parts(items), block));

    [Theory]
    [InlineData(201, 1, 1, 51)]
    [InlineData(202, 1, 1, 50)]
    [InlineData(300, 4, 1, 51)]
    public void EmptiedItemsAreNotOpenedAndDoNotCount(int items, int emptied, int first, int last) =>
        Assert.Equal((first, last), MaterialBlocks.Reach([.. Parts(items).Select((part, at) => part with { Emptied = at < emptied })], 1));

    [Theory]
    [InlineData(400, 1, 1, 50)]
    [InlineData(402, 2, 2, 51)]
    public void SearchOfOneAuthorCountsOnlyTheItemsOfTheAuthor(int items, int block, int first, int last)
    {
        var view = Asked(items, 2, (MaterialText.SearchKey, "zqx"), (MaterialText.ActKey, MaterialText.SearchAct), (MaterialText.AuthorKey, First));

        Assert.True(view.Searched);
        Assert.Equal((block, (first, last)), (view.Block, view.Reach));
    }

    // A search that opens everything shows the block of the item, as does the button pressed with no term to look for.
    [Theory]
    [InlineData(200, "zqx", 1)]
    [InlineData(201, "zqx", 3)]
    [InlineData(201, " ", 1)]
    public void SearchKeepsTheBlockOpenOnlyWhenItCannotOpenEveryItem(int items, string term, int block) =>
        Assert.Equal(block, Asked(items, 3, (MaterialText.SearchKey, term), (MaterialText.ActKey, MaterialText.SearchAct)).Block);

    // Block 3 holds the items 108 to 111: from the newest, the last of them is the first of block 48, whatever number the page had.
    [Theory]
    [InlineData(MaterialText.NewestFirst, "", 48)]
    [InlineData("", "", 3)]
    [InlineData("", Second, 2)]
    public void SearchInAnotherOrderOrOfAnotherAuthorStartsFromWhatWasOpen(string order, string author, int block)
    {
        (string, string)[] asked = [(MaterialText.SearchKey, "zqx"), (MaterialText.ActKey, MaterialText.SearchAct), (MaterialText.OrderKey, order), (MaterialText.AuthorKey, author)];

        Assert.Equal(block, Asked(author.Length == 0 ? 201 : 402, 3, ["108", "109", "110", "111"], asked).Block);
    }

    // The number of the block open says nothing of the items of the author: the search starts from the block of the item being annotated, the 110.
    [Fact]
    public void SearchOfAnAuthorWithNothingInTheBlockOpenStartsFromTheBlockOfTheItem()
    {
        (string, string)[] asked = [(MaterialText.SearchKey, "zqx"), (MaterialText.ActKey, MaterialText.SearchAct), (MaterialText.AuthorKey, First)];

        Assert.Equal(2, Asked(402, 3, ["109", "111"], asked, item: 110).Block);
    }

    [Fact]
    public async Task SearchPostsTheItemsOfTheBlockItIsAskedFrom()
    {
        var page = await ScreenPattern.DocumentAsync(
            typeof(MaterialText), new Dictionary<string, object?> { [nameof(MaterialText.Shown)] = new MaterialText.View(100, "conversation", Parts(201), 3) });

        Assert.Equal(["108", "109", "110", "111"], page.QuerySelectorAll($"[role=search] input[name={MaterialText.OpenKey}]").Select(item => item.GetAttribute("value")));
    }

    [Fact]
    public async Task SearchThatOpensEveryItemSaysNothingOfALimit()
    {
        var page = await FindingsAsync(200, 1, found: 100);

        Assert.Equal("1 ocorrência de “zqx”: 1 neste bloco.", SaidIn(page));
        Assert.Empty(page.QuerySelectorAll("form"));
    }

    [Fact]
    public async Task SearchThatStopsAtTheLimitSaysWhereItLookedAndGoesOnFromTheNextBlock()
    {
        var page = await FindingsAsync(201, 1, found: 104);

        Assert.Equal(
            "1 ocorrência de “zqx”: 0 neste bloco, 1 no bloco 2. Cada busca abre até 200 textos, e esta foi feita nos blocos 1 a 50 de 51. Para procurar no resto, busque a partir do bloco 51.",
            SaidIn(page));
        Assert.Equal(("51", "zqx", MaterialText.SearchAct, "Buscar a partir do bloco 51"), GoingOn(page));
    }

    [Fact]
    public async Task SearchOfTheLastBlocksThatFindsNothingNamesThemAndGoesBackToTheStart()
    {
        var page = await FindingsAsync(201, 2, found: null);

        Assert.Equal(
            "Nenhuma ocorrência de “zqx” nos blocos 2 a 51. Cada busca abre até 200 textos, e esta foi feita nos blocos 2 a 51 de 51. Para procurar nos blocos anteriores, busque do começo.",
            SaidIn(page));
        Assert.Equal(("1", "zqx", MaterialText.SearchAct, SearchFindings.FromTheStart), GoingOn(page));
    }

    [Fact]
    public async Task SearchOfTheLastBlockAloneNamesItAsOne() =>
        Assert.StartsWith("Nenhuma ocorrência de “zqx” no bloco 51. ", SaidIn(await FindingsAsync(201, 51, found: null)), StringComparison.Ordinal);

    [Fact]
    public void SearchIsNotCutInTheMiddleOfAnEmoji() =>
        Assert.Equal(new string('z', 199), Asked(1, 1, (MaterialText.SearchKey, new string('z', 199) + "😀")).Search);

    /// <summary>What the screen would show of a conversation of two authors in turns, asked with the fields given from the block given.</summary>
    private static MaterialText.View Asked(int items, int block, params (string Key, string Value)[] fields) => Asked(items, block, [], fields);

    private static MaterialText.View Asked(int items, int block, string[] open, (string Key, string Value)[] fields, long item = 100)
    {
        var form = fields.Append((Key: MaterialText.BlockKey, Value: block.ToString(CultureInfo.InvariantCulture))).ToDictionary(field => field.Key, field => new StringValues(field.Value));
        form[MaterialText.OpenKey] = open;
        return MarkingAsked.ViewOf(item, new MaterialOutline(9, Parts(items)), new FormCollection(form));
    }

    private static Task<IHtmlDocument> FindingsAsync(int items, int block, long? found) =>
        ScreenPattern.DocumentAsync(typeof(SearchFindings), new Dictionary<string, object?>
        {
            [nameof(SearchFindings.Shown)] = new MaterialText.View(100, "conversation", Parts(items), block) { Search = "zqx", Searched = true },
            [nameof(SearchFindings.Texts)] = Parts(items).ToDictionary(
                part => part.ItemId, part => new ContentReadResult { Outcome = ContentReadOutcome.Read, Text = part.ItemId == found ? "um zqx" : "nada" }),
        });

    private static string SaidIn(IHtmlDocument page) => Assert.Single(page.QuerySelectorAll("[role=status]")).TextContent;

    private static (string? Block, string? Term, string? Act, string Label) GoingOn(IHtmlDocument page)
    {
        var button = Assert.Single(page.QuerySelectorAll<IHtmlButtonElement>("button"));
        return (page.QuerySelector($"input[name={MaterialText.BlockKey}]")?.GetAttribute("value"), page.QuerySelector($"input[name={MaterialText.SearchKey}]")?.GetAttribute("value"), button.Value, button.TextContent.Trim());
    }

    private static IReadOnlyList<MaterialPart> Parts(int items) =>
        [.. Enumerable.Range(0, items).Select(at => new MaterialPart(100 + at, "conversation", new ItemStructure(at, AuthorMarker: at % 2 == 0 ? First : Second), Emptied: false))];
}
