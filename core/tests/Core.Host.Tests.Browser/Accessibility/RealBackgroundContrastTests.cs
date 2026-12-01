using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Fixtures;
using Xunit.Sdk;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>
/// The measure of the contrast over the background as drawn, on pages made up for the test: a page that stands still passes, a page that moves between the reading of the texts and the
/// photograph fails as a page that changed and still shows the texts under their ratio, and a text under its ratio leaves, apart from the same failure as before, what was measured.
/// </summary>
[Trait("Category", "Browser")]
public sealed partial class RealBackgroundContrastTests(BrowserFixture browser)
{
    private const string Blank = "about:blank";
    private const double Drop = 40;
    private const string Changed = "The page changed between the reading and the photograph";
    private const string Still = "<body style=\"margin:0;background:#fff\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#000\">Texto parado de prova</p></body>";
    private const string Moving = "<body style=\"margin:0;background:#fff\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#000\">Texto que se move de prova</p></body>";
    private const string Faint = "<body style=\"margin:0;background:#888\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#777\">Texto fraco de prova</p></body>";
    private const string FaintMoving = "<body style=\"margin:0;background:#888\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#777\">Texto fraco que se move</p></body>";

    /// <summary>The text goes 40 px down as soon as the style that hides it reaches the head, that is, after the reading and before the photograph.</summary>
    private const string MoveOnHiding = "() => { new MutationObserver(() => { document.querySelector('p').style.top = '70px'; }).observe(document.head, { childList: true }); }";

    private const string BreakMatching = "() => { Element.prototype.matches = () => { throw new Error('made up'); }; }";

    [Fact]
    public async Task APageThatStandsStillPasses()
    {
        await using var tab = await OpenAsync(Still);

        var failure = await Record.ExceptionAsync(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Null(failure);
        Assert.Empty(TestContext.Current.TestOutputHelper!.Output);
    }

    [Fact]
    public async Task APageThatMovesBetweenTheReadingAndThePhotographFailsAsAPageThatChanged()
    {
        await using var tab = await OpenAsync(Moving);
        _ = await tab.Page.EvaluateAsync<object>(MoveOnHiding);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        var move = MoveLine().Match(failure.Message);

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        Assert.True(move.Success, $"The failure does not show the text that moved: {failure.Message}");
        Assert.Equal(Drop, double.Parse(move.Groups[2].Value, CultureInfo.InvariantCulture) - double.Parse(move.Groups[1].Value, CultureInfo.InvariantCulture), 2);
    }

    [Fact]
    public async Task APageThatMovesAndHasAFaintTextShowsBothTheChangeAndTheList()
    {
        await using var tab = await OpenAsync(FaintMoving);
        _ = await tab.Page.EvaluateAsync<object>(MoveOnHiding);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        Assert.Contains("Texto fraco que se move (1.26 of 4.5)", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFaintTextFailsAsBeforeAndLeavesWhatWasMeasuredInTheOutput()
    {
        await using var tab = await OpenAsync(Faint);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));
        var output = TestContext.Current.TestOutputHelper!.Output;

        Assert.Contains("Texto fraco de prova (1.26 of 4.5)", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Changed, failure.Message, StringComparison.Ordinal);
        Assert.Contains("Texto fraco de prova: box 20,", output, StringComparison.Ordinal);
        Assert.Contains("color 119,119,119 alpha 1", output, StringComparison.Ordinal);
        Assert.Contains("darkest 136,136,136 lightest 136,136,136", output, StringComparison.Ordinal);
        Assert.Contains("scrollY 0 at the reading, 0 at the photograph", output, StringComparison.Ordinal);
        Assert.Contains("hover false", output, StringComparison.Ordinal);
        Assert.True(File.Exists(PhotographIn(output)), "The photograph of the failure was not saved.");
    }

    [Fact]
    public async Task AnErrorInsideTheDiagnosisKeepsTheFailureAsItWas()
    {
        await using var tab = await OpenAsync(Faint);
        _ = await tab.Page.EvaluateAsync<object>(BreakMatching);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains("Texto fraco de prova (1.26 of 4.5)", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Changed, failure.Message, StringComparison.Ordinal);
    }

    private static string PhotographIn(string output) => PhotographLine().Match(output).Groups[1].Value.Trim();

    [GeneratedRegex("^Photograph of the failure: (.+)$", RegexOptions.Multiline)]
    private static partial Regex PhotographLine();

    [GeneratedRegex(@"Texto que se move de prova: 20,([0-9.]+) [0-9.]+x[0-9.]+ -> Texto que se move de prova: 20,([0-9.]+) [0-9.]+x[0-9.]+")]
    private static partial Regex MoveLine();

    private async Task<BrowserTab> OpenAsync(string html)
    {
        var tab = await browser.OpenAsync(Blank);
        try
        {
            await tab.Page.SetContentAsync(html);
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
