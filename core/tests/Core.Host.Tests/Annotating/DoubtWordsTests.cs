using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests.Annotating;

/// <summary>The list of words beside the glossary as the server renders it, before any route: what it offers under each item, what a choice sends, and what each refusal says.</summary>
public sealed class DoubtWordsTests
{
    private static readonly Dictionary<long, ContentReadResult> Texts = new()
    {
        [7] = new() { Outcome = ContentReadOutcome.Read, Text = "zqxalfa zqxbeta, ZQXALFA." },
        [9] = new() { Outcome = ContentReadOutcome.Read, Text = "zqxalfa" },
    };

    [Fact]
    public async Task EveryItemOfTheBlockHasItsWordsInTheirOrderAndAChoiceSendsOnlyNumbers()
    {
        var page = await RenderAsync(DoubtWords.Standing.Asked, Texts);

        var groups = page.QuerySelectorAll("optgroup");
        Assert.Equal(["Item 7", "Item 9"], groups.Select(group => group.GetAttribute("label")));
        Assert.Equal(
            [("7:0", "zqxalfa"), ("7:1", "zqxbeta"), ("9:0", "zqxalfa")],
            groups.SelectMany(group => group.Children).Cast<IHtmlOptionElement>().Select(option => (option.Value, option.Text)));
        Assert.Equal("", List(page).Value);
        Assert.Empty(page.QuerySelectorAll("[role=alert], textarea, input:not([type=hidden])"));
    }

    [Fact]
    public async Task ListNotAskedOffersOnlyToOpenIt()
    {
        var closed = await RenderAsync(doubt: null, texts: null);
        var repeated = await RenderAsync(doubt: null, texts: null, repeated: true);

        Assert.Empty(closed.QuerySelectorAll("select"));
        Assert.Equal(DoubtWords.OpenAct, Assert.Single(closed.QuerySelectorAll("button")).GetAttribute("value"));
        Assert.Contains(DoubtWords.OpenNote, closed.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(DoubtWords.RepeatedNote, closed.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains(DoubtWords.RepeatedNote, repeated.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BlockWithNoItemOfThePersonOffersNoListAndClaimsNoReading()
    {
        var page = await RenderAsync(DoubtWords.Standing.Asked, []);

        Assert.Contains(DoubtWords.NothingOfYours, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(MaterialText.ReadDone, page.Body.TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll("select, button"));
        Assert.NotNull(page.GetElementById("duvida-cancelar"));
    }

    [Theory]
    [InlineData(DoubtWords.Standing.NothingChosen, DoubtWords.NothingChosen)]
    [InlineData(DoubtWords.Standing.Outdated, DoubtWords.Outdated)]
    [InlineData(DoubtWords.Standing.NotRaised, DoubtWords.NotRaised)]
    public async Task DoubtNotRaisedSaysWhyAndTakesTheFocusToTheList(DoubtWords.Standing standing, string said)
    {
        var page = await RenderAsync(standing, Texts);

        Assert.Contains(said, page.GetElementById("duvida-formulario")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(DoubtWords.WordField, Assert.Single(page.QuerySelectorAll("[autofocus]")).GetAttribute("name"));
        Assert.Equal(standing == DoubtWords.Standing.NothingChosen, List(page).HasAttribute("aria-invalid"));
    }

    [Fact]
    public async Task WhoLeftTheAnnotationIsToldSoAndOfferedNoList()
    {
        var page = await RenderAsync(DoubtWords.Standing.FunctionLost, texts: null);

        Assert.Contains("você já não é da Anotação neste domínio, e nada foi registrado", Assert.Single(page.QuerySelectorAll("[role=alert]")).TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll("form, button, select"));
    }

    [Theory]
    [InlineData(DoubtWords.Standing.Asked, StatusCodes.Status200OK)]
    [InlineData(DoubtWords.Standing.NothingChosen, StatusCodes.Status400BadRequest)]
    [InlineData(DoubtWords.Standing.Outdated, StatusCodes.Status400BadRequest)]
    [InlineData(DoubtWords.Standing.FunctionLost, StatusCodes.Status403Forbidden)]
    [InlineData(DoubtWords.Standing.NotRaised, StatusCodes.Status503ServiceUnavailable)]
    public void EachStandingAnswersWithItsStatus(DoubtWords.Standing standing, int status) => Assert.Equal(status, MarkingDoubt.StatusOf(standing));

    private static IHtmlSelectElement List(IHtmlDocument page) => Assert.Single(page.QuerySelectorAll<IHtmlSelectElement>("select"));

    // Item 8 was emptied, so it has no text and no words.
    private static Task<IHtmlDocument> RenderAsync(DoubtWords.Standing? doubt, Dictionary<long, ContentReadResult>? texts, bool repeated = false) =>
        ScreenPattern.DocumentAsync(typeof(DoubtWords), new Dictionary<string, object?>
        {
            [nameof(DoubtWords.Shown)] = new MaterialText.View(7, null, [new(7, null, null, Emptied: false), new(8, null, null, Emptied: true), new(9, null, null, Emptied: false)], 1) { Repeated = repeated },
            [nameof(DoubtWords.Doubt)] = doubt,
            [nameof(DoubtWords.Texts)] = texts,
        });
}
