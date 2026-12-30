using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>What a rendered screen shows of the pattern of decision 0058: no explaining paragraph under the title, and the rule of the business folded away under "Como funciona".</summary>
internal static class ScreenPattern
{
    /// <summary>The screen as the server renders it, with no database reached.</summary>
    public static async Task<string> RenderAsync(Type screen, IDictionary<string, object?> given) => WebUtility.HtmlDecode(await MarkupAsync(screen, given));

    /// <summary>The screen as the server renders it, read into a document that the test queries by role and id.</summary>
    public static async Task<IHtmlDocument> DocumentAsync(Type screen, IDictionary<string, object?> given) => await new HtmlParser().ParseDocumentAsync(await MarkupAsync(screen, given));

    private static async Task<string> MarkupAsync(Type screen, IDictionary<string, object?> given)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync(screen, ParameterView.FromDictionary(given))).ToHtmlString());
    }

    /// <summary>The page has no explaining paragraph under the title; the one line of situation, of up to 90 characters, is the only paragraph allowed there.</summary>
    public static void HasNoLead(string page)
    {
        Assert.DoesNotMatch(new Regex(@"</h1>\s*<p(?! class=""status"")[ >]", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
        Assert.DoesNotContain("class=\"lead\"", page, StringComparison.Ordinal);
        if (StatusOf(page) is { } status)
        {
            Assert.InRange(Words(status).Length, 1, 90);
            HasShortSentences(status);
        }
    }

    /// <summary>The words of the line of situation right under the title, without its markup and the sign a mark only repeats; null when the page has none.</summary>
    public static string? StatusOf(string page)
    {
        var line = new Regex(@"</h1>\s*<p class=""status"">(.*?)</p>", RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Match(page);
        return line.Success ? Words(new Regex(@"<span[^>]*aria-hidden=""true""[^>]*>[^<]*</span>", RegexOptions.None, TimeSpan.FromSeconds(1)).Replace(line.Groups[1].Value, "")) : null;
    }

    /// <summary>The title says its purpose in five words at most.</summary>
    public static void TitleHasAtMostFiveWords(string page)
    {
        var title = new Regex("<h1>(.*?)</h1>", RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Match(page);
        Assert.True(title.Success);
        Assert.InRange(Words(title.Groups[1].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 5);
    }

    /// <summary>Every notice on the page says one sentence: what happened and, if anything, what to do.</summary>
    public static void NoticesSayOneSentence(string page)
    {
        foreach (var notice in Notices(page))
        {
            SaysOneSentence(notice);
        }
    }

    /// <summary>Rule 2: every sentence of the notices of the page has fifteen words at most.</summary>
    public static void SentencesAreShort(string page)
    {
        foreach (var notice in Notices(page))
        {
            HasShortSentences(notice);
        }
    }

    /// <summary>Rule 2: every sentence of the text has fifteen words at most.</summary>
    public static void HasShortSentences(string text)
    {
        foreach (var sentence in new Regex(@"(?<=[.!?])\s+", RegexOptions.None, TimeSpan.FromSeconds(1)).Split(Words(text)))
        {
            Assert.True(sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 15, $"Over fifteen words: {sentence}");
        }
    }

    /// <summary>Rule 7: a notice is one sentence, with no full stop followed by more words.</summary>
    public static void SaysOneSentence(string text) =>
        Assert.DoesNotMatch(new Regex(@"[.!?]\s+\S", RegexOptions.None, TimeSpan.FromSeconds(1)), Words(text));

    /// <summary>How many sections of the page have the border of a panel.</summary>
    public static int Panels(string page) => new Regex(@"class=""panel[ ""]", RegexOptions.None, TimeSpan.FromSeconds(1)).Count(page);

    private static IEnumerable<string> Notices(string page) =>
        new Regex(@"<div class=""notice [^""]*""[^>]*>.*?<p>(.*?)</p>\s*</div>", RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Matches(page).Select(notice => notice.Groups[1].Value);

    private static string Words(string markup) =>
        new Regex(@"\s+", RegexOptions.None, TimeSpan.FromSeconds(1)).Replace(new Regex("<[^>]+>", RegexOptions.None, TimeSpan.FromSeconds(1)).Replace(markup, " "), " ").Trim();

    /// <summary>The text is shown only inside the folded "Como funciona", never in front.</summary>
    public static void IsFolded(string page, string text) => IsFoldedUnder(page, "Como funciona", text);

    /// <summary>The text is shown only inside the folded part that the summary names, never in front.</summary>
    public static void IsFoldedUnder(string page, string summary, string text)
    {
        var folded = new Regex($"""<details class="more"(?: id="[^"]+")?><summary>{Regex.Escape(summary)}</summary>""", RegexOptions.None, TimeSpan.FromSeconds(1)).Match(page);
        Assert.True(folded.Success, $"The page has no folded \"{summary}\".");
        var start = folded.Index;
        var end = page.IndexOf("</details>", start, StringComparison.Ordinal);
        var at = page.IndexOf(text, StringComparison.Ordinal);

        Assert.InRange(at, start, end);
        Assert.Equal(at, page.LastIndexOf(text, StringComparison.Ordinal));
    }

    /// <summary>The cells of each row of the table as a person reads them: the glyph of a mark, hidden from assistive technology, is left out.</summary>
    public static string[][] RowsOf(IParentNode page) => [.. page.QuerySelectorAll("tbody tr").Select(row => row.Children.Select(Read).ToArray())];

    /// <summary>What the element says to a person, without the glyph of a mark.</summary>
    public static string Read(IElement cell) =>
        string.Concat(cell.Descendants<IText>().Where(text => text.ParentElement?.Closest("[aria-hidden=true]") is null).Select(text => text.Data)).Replace('\u00a0', ' ').Trim();
}
