using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>The text read on the screen of the item says that the reading was recorded, naming the term of the grant when the grant declared one and no term when it did not.</summary>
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
