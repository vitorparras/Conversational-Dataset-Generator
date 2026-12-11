using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Custody.Verification;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the chain in the pattern of decision 0058 (issue 872): no explaining paragraph and no panels, the verification asked for as the one primary action and the seal after it, who
/// asked only in the history, the rule of the business folded, and each notice in one sentence. Found by role and id, with no sentence or markup of the screen fixed in the test.
/// </summary>
public sealed class ChainScreenTextTests
{
    private const string History = "section[aria-labelledby=historico-titulo]";
    private const string Notices = "[role=status], [role=alert]";
    private const string Protection = "Que a cadeia não foi refeita até o último selo guardado fora da base.";
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);
    private static readonly RecordedVerification Broken = new(At, false, 18_432, 9_120, 7, "zqx-pessoa");

    [Fact]
    public async Task TheVerificationIsTheOnePrimaryActionWithTheSealAfterItAndNoPanel()
    {
        using var page = await ShownAsync(asked: false);

        ScreenPattern.HasNoLead(page.Body!.InnerHtml);
        Assert.Empty(page.QuerySelectorAll(".panel"));
        var primary = Assert.Single(page.QuerySelectorAll(".button--primary"));
        Assert.Equal("cadeia-verificar", primary.Id);
        Assert.Equal(ScreenPaths.ChainCheck, primary.GetAttribute("href"));
        Assert.Equal("selo-emitir", primary.NextElementSibling?.Id);
    }

    [Fact]
    public async Task WhoAskedIsOnlyInTheHistoryAndTheRuleOfTheBusinessIsFoldedAfterIt()
    {
        using var page = await ShownAsync(asked: false);
        var history = page.QuerySelector(History)!;
        var folded = page.QuerySelector("details")!;

        Assert.Equal("H2", page.GetElementById("historico-titulo")?.TagName);
        Assert.Contains("zqx-pessoa", history.TextContent, StringComparison.Ordinal);
        Assert.Equal(1, Occurrences(page.Body!.TextContent, "zqx-pessoa"));
        Assert.True(history.CompareDocumentPosition(folded).HasFlag(DocumentPositions.Following));
        Assert.DoesNotContain(page.QuerySelectorAll("p"), paragraph => paragraph.Closest($"details, {Notices}") is null);
        Assert.Equal(1, Occurrences(page.Body.TextContent, Protection));
        Assert.Contains(Protection, folded.TextContent, StringComparison.Ordinal);

        // What the incident must say: the domain it affects only accepts reading.
        Assert.Contains(page.QuerySelectorAll("dd"), fact => fact.TextContent.Contains("só aceita leitura", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheNoticesSayWhatHappenedInOneSentence()
    {
        using var asked = await ShownAsync(asked: true);
        using var unreadable = await ScreenPattern.DocumentAsync(
            typeof(ChainScreen),
            new Dictionary<string, object?> { ["History"] = Array.Empty<RecordedVerification>(), ["Protection"] = "zqx", ["Unreadable"] = true });

        var told = asked.QuerySelectorAll("[role=status]");
        Assert.Equal(2, told.Length);
        Assert.Contains(told, notice => notice.TextContent.Contains("24", StringComparison.Ordinal));
        var failed = Assert.Single(unreadable.QuerySelectorAll(Notices));
        Assert.Equal("alert", failed.GetAttribute("role"));
        Assert.All(told.Append(failed), notice => ScreenPattern.SaysOneSentence(notice.TextContent));
        Assert.Equal("cadeia-tentar-de-novo", Assert.Single(unreadable.QuerySelectorAll(".button--primary")).Id);
    }

    [Fact]
    public async Task TheLastSealIsShownEvenWithNoVerificationRecorded()
    {
        using var page = await ScreenPattern.DocumentAsync(
            typeof(ChainScreen),
            new Dictionary<string, object?> { ["History"] = Array.Empty<RecordedVerification>(), ["Protection"] = "zqx", ["LastSeal"] = At });

        var shown = Assert.Single(FactOf(page, ChainScreen.LastSealTerm).QuerySelectorAll("time"));
        Assert.Equal(At, DateTimeOffset.Parse(shown.GetAttribute("datetime")!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task AnIncidentOpenedByTheSealSaysTheVerificationIsBlockedAndNotThatNoSealIsRecorded()
    {
        using var blocked = await SealedAsync(new RecordedVerification(At, false, 18_432, null, SealFailure: SealOutcome.CountBelowSealed));
        using var whole = await SealedAsync(new RecordedVerification(At, true, 18_432, null));
        using var broken = await SealedAsync(Broken);

        Assert.Contains(ChainScreen.BlockedBySeal, LastSealOf(blocked), StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.NoSeal, blocked.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(ChainScreen.NoSeal, LastSealOf(whole), StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.BlockedBySeal, whole.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(ChainScreen.NoSeal, LastSealOf(broken), StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.BlockedBySeal, broken.Body!.TextContent, StringComparison.Ordinal);
    }

    private static IElement FactOf(IHtmlDocument page, string term) => page.QuerySelectorAll("dt").Single(name => name.TextContent == term).NextElementSibling!;

    private static string LastSealOf(IHtmlDocument page) => FactOf(page, ChainScreen.LastSealTerm).TextContent;

    private static int Occurrences(string text, string part) => text.Split(part).Length - 1;

    private static Task<IHtmlDocument> SealedAsync(RecordedVerification last) => ScreenPattern.DocumentAsync(
        typeof(ChainScreen),
        new Dictionary<string, object?> { ["Last"] = last, ["History"] = new[] { last }, ["Protection"] = "zqx" });

    private static Task<IHtmlDocument> ShownAsync(bool asked) => ScreenPattern.DocumentAsync(typeof(ChainScreen), new Dictionary<string, object?>
    {
        ["Last"] = Broken,
        ["History"] = new[] { Broken },
        ["Interval"] = TimeSpan.FromHours(24),
        ["Overdue"] = asked,
        ["Protection"] = Protection,
        ["LastSeal"] = At,
        ["SealAction"] = true,
        ["Asked"] = asked,
    });
}
