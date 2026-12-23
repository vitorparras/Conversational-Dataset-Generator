using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Core.Host.Screens;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>
/// The text read on the screen of the item says that the reading was recorded, naming the term of the grant when the grant declared one and no term when it did not; a post sent
/// again says that the text was already opened from the page and offers the button again, posting the readings it saw.
/// </summary>
public sealed class ItemScreenTests
{
    private const string Term = "zqx-termo/7";

    [Fact]
    public async Task ReadingUnderAGrantWithATermNamesIt()
    {
        var page = await ReadAsync(Term);

        Assert.Equal($"{ItemScreen.ReadDone}, {Term}.", NoticeOf(page));
    }

    [Fact]
    public async Task ReadingUnderAGrantWithoutATermNamesNone()
    {
        var page = await ReadAsync(term: null);

        Assert.Equal($"{ItemScreen.ReadDone}.", NoticeOf(page));
    }

    [Fact]
    public async Task PostSentAgainSaysSoAndOffersTheButtonWithTheReadingsSeen()
    {
        var page = await ScreenPattern.RenderAsync(typeof(ItemScreen), new Dictionary<string, object?>
        {
            [nameof(ItemScreen.Entry)] = new CollectionEntry(11, 3, DateTimeOffset.UnixEpoch, Form: null, CollectionCondition.Held),
            [nameof(ItemScreen.Readings)] = 4L,
            [nameof(ItemScreen.Repeated)] = true,
        });

        Assert.Contains($"{ItemScreen.RepeatedNote}</p>", page, StringComparison.Ordinal);
        Assert.Contains($"<input type=\"hidden\" name=\"{ItemScreen.SeenKey}\" value=\"4\" />", page, StringComparison.Ordinal);
        Assert.Contains("id=\"abrir-texto\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain($"id=\"{ItemScreen.TextAnchor}\"", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CollectionAnnotation.InDivergence, "Em divergência", "waiting")]
    [InlineData(CollectionAnnotation.Resolved, "Resolvido", "good")]
    [InlineData(CollectionAnnotation.Undecidable, "Não decidível", "bad")]
    public async Task FactsSayTheStateOfTheAnnotation(CollectionAnnotation state, string said, string tone)
    {
        var facts = await FactsAsync(state, emptied: null);

        var mark = facts.QuerySelectorAll("dt").Single(term => term.TextContent == "Anotação").NextElementSibling?.QuerySelector(".mark");
        Assert.EndsWith(said, mark?.TextContent, StringComparison.Ordinal);
        Assert.Contains($"mark--{tone}", mark?.ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FactsOfAnEmptiedItemSayNoStateOfTheAnnotation()
    {
        var facts = (await FactsAsync(CollectionAnnotation.Closed, new EmptiedItem(DateTimeOffset.UnixEpoch, "zqx-curadora", EmptyingMotive.ContractRequirement, "PROT-2026/0611"))).TextContent;

        Assert.Contains("Esvaziado em", facts, StringComparison.Ordinal);
        Assert.DoesNotContain("Anotação", facts, StringComparison.Ordinal);
        Assert.DoesNotContain("Fechado", facts, StringComparison.Ordinal);
    }

    private static async Task<IElement> FactsAsync(CollectionAnnotation state, EmptiedItem? emptied)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ItemScreen), new Dictionary<string, object?>
        {
            [nameof(ItemScreen.Entry)] = new CollectionEntry(11, 3, DateTimeOffset.UnixEpoch, Form: null, CollectionCondition.Held) { Annotation = state },
            [nameof(ItemScreen.Emptied)] = emptied,
        });
        return page.QuerySelector("section[aria-labelledby='item-fatos-titulo']")!;
    }

    private static Task<string> ReadAsync(string? term) =>
        ScreenPattern.RenderAsync(typeof(ItemScreen), new Dictionary<string, object?>
        {
            [nameof(ItemScreen.Entry)] = new CollectionEntry(11, 3, DateTimeOffset.UnixEpoch, Form: null, CollectionCondition.Held),
            [nameof(ItemScreen.Outcome)] = ContentReadOutcome.Read,
            [nameof(ItemScreen.Text)] = "zqx-texto",
            [nameof(ItemScreen.Term)] = term,
        });

    // The words of the notice inside the text read, after the word that marks its kind.
    private static string NoticeOf(string page) =>
        Regex.Match(page, $@"id=""{ItemScreen.TextAnchor}""[^>]*>\s*<div class=""notice[^""]*"" role=""status"">.*?<span class=""notice__kind"">[^<]*</span>\s*(?<said>[^<]*)</p>",
            RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Groups["said"].Value.Trim();
}
