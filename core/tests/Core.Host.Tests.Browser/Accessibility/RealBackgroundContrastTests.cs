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
    private const decimal Drop = 40;
    private const string Changed = "The page changed between the reading and the photograph";
    private const string Still = "<body style=\"margin:0;background:#fff\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#000\">Texto parado de prova</p></body>";
    private const string Moving = "<body style=\"margin:0;background:#fff\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#000;font:400 16px/20px monospace\">"
        + "Texto que se move de prova</p></body>";

    /// <summary>The same text, with an animation that takes it 40 px down at its very end, a thousand seconds away; only a photograph that ends the animations ends it.</summary>
    private const string Animated = "<style>@keyframes drop { to { top: 70px; } } .dropping { animation: drop 1000s steps(1, end) forwards; }</style>" + Moving;

    /// <summary>The same text on a long page, far below the window; its place is on the page, so the scroll does not move it.</summary>
    private const string Long = "<body style=\"margin:0;height:3000px;background:#fff\"><p style=\"position:absolute;left:20px;top:1200px;margin:0;color:#000;font:400 16px/20px monospace\">"
        + "Texto que se move de prova</p></body>";
    private const string Faint = "<body style=\"margin:0;height:3000px;background:#888\"><p style=\"position:absolute;left:20px;top:1200px;margin:0;color:#777;"
        + "background:linear-gradient(to right,#888 50%,#999 50%)\">Texto fraco de prova</p></body>";
    private const string FaintMoving = "<body style=\"margin:0;background:#888\"><p style=\"position:absolute;left:20px;top:30px;margin:0;color:#777\">Texto fraco que se move</p></body>";

    /// <summary>A form below the window whose bar, pinned to the foot of the window, is drawn over its first line in a photograph of the whole page.</summary>
    private const string Pinned = "<body style=\"margin:0;background:#fff\"><div style=\"height:2000px\"></div><form style=\"margin:0\"><p style=\"margin:0;color:#000\">Primeira linha de prova</p>"
        + "<div style=\"height:300px\"></div><div id=\"barra\" style=\"position:sticky;bottom:0;height:60px;background:#111;color:#fff\">Barra de prova</div></form></body>";

    /// <summary>Runs the step that follows right after the document adopts or drops a sheet, the moment the style that hides the text comes in and goes out.</summary>
    private const string OnHiding = "const own = Object.getOwnPropertyDescriptor(Document.prototype, 'adoptedStyleSheets'); "
        + "Object.defineProperty(document, 'adoptedStyleSheets', { get() { return own.get.call(this); }, set(sheets) { own.set.call(this, sheets); ";

    private const string Hooked = " } }); }";

    /// <summary>The text goes 40 px down as soon as the style that hides it comes in, that is, after the reading and before the photograph.</summary>
    private const string MoveOnHiding = "() => { " + OnHiding + "document.querySelector('p').style.top = '70px';" + Hooked;

    /// <summary>The animation starts as soon as the style that hides the text comes in, so the text is still in place right before the photograph.</summary>
    private const string AnimateOnHiding = "() => { " + OnHiding + "document.querySelector('p').classList.add('dropping');" + Hooked;

    /// <summary>The elements that moved become one the browser cannot find, so the reading of the fonts that draw it fails.</summary>
    private const string BreakMoved = "() => { Object.defineProperty(window, 'movedElements', { get: () => [{ text: 'Elemento inventado' }], set() {} }); }";

    /// <summary>The elements that moved become something the test cannot list, so the reading of the fonts fails before it reaches the browser.</summary>
    private const string BreakMovedList = "() => { Object.defineProperty(window, 'movedElements', { get: () => ({ some: () => false, push() {} }), set() {} }); }";

    private const string BreakMatching = "() => { Element.prototype.matches = () => { throw new Error('made up'); }; }";

    /// <summary>The details of the measure become something the test cannot read back, so the reading of them fails outside the page.</summary>
    private const string BreakDetails = "() => { Object.defineProperty(window, 'contrastDetails', { get: () => ({ push() {} }), set() {} }); }";

    private const string ScrollDown = "() => { scrollTo(0, 1000); }";

    /// <summary>The page scrolls 100 px further as soon as the style that hides the text comes in; the text sits on the page, not on the window, so its box stays.</summary>
    private const string ScrollOnHiding = "() => { " + OnHiding + "scrollTo(0, 1100);" + Hooked;

    /// <summary>As soon as the style that hides the text comes in, the page scrolls to 1100 px and the text goes 40 px down on the page.</summary>
    private const string ScrollAndMoveOnHiding = "() => { " + OnHiding + "scrollTo(0, 1100); document.querySelector('p').style.top = '1240px';" + Hooked;

    private const string FaintFailure = "Texto fraco de prova (1.26 of 4.5)";
    private const string PhotographBytes = "iVBORw0KGgo";
    private const float PointerX = 40;
    private const float PointerY = 210;

    [Fact]
    public async Task APageThatStandsStillPasses()
    {
        await using var tab = await OpenAsync(Still);

        var failure = await Record.ExceptionAsync(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Null(failure);
        Assert.Empty(TestContext.Current.TestOutputHelper!.Output);
    }

    [Fact]
    public async Task ATextUnderABarPinnedToTheFootIsMeasuredInItsOwnPlace()
    {
        await using var tab = await OpenAsync(Pinned);

        await RealBackgroundContrast.AssertAaAsync(tab.Page);

        Assert.Equal("sticky 0px", await tab.Page.EvaluateAsync<string>("() => { const s = getComputedStyle(document.querySelector('#barra')); return `${s.position} ${s.bottom}`; }"));
    }

    [Theory]
    [InlineData("color:#000", "Primeira linha de prova")]
    [InlineData("color:#fff", "Barra de prova")]
    public async Task AFaintTextUnderABarPinnedToTheFootOrInItStillFails(string readable, string text)
    {
        await using var tab = await OpenAsync(Pinned.Replace(readable, "color:#777;background:#888", StringComparison.Ordinal));

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains($"{text} (1.26 of 4.5)", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageThatMovesBetweenTheReadingAndThePhotographFailsAsAPageThatChanged()
    {
        await using var tab = await OpenAsync(Moving);
        _ = await tab.Page.EvaluateAsync<object>(MoveOnHiding);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        var (beforeThePhotograph, afterThePhotograph) = Drops(failure.Message);

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        AssertDrop(Drop, beforeThePhotograph, failure.Message);
        AssertDrop(Drop, afterThePhotograph, failure.Message);
        Assert.Contains("scrollY 0 at the reading, 0 before the photograph, 0 after the photograph", failure.Message, StringComparison.Ordinal);
        Assert.Matches(DrawnLine(), failure.Message);
    }

    [Fact]
    public async Task APageThatScrollsAndMovesWhenTheTextIsHiddenTellsTheScrollOfEachMoment()
    {
        await using var tab = await OpenAsync(Long);
        _ = await tab.Page.EvaluateAsync<object>(ScrollAndMoveOnHiding);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        // Nothing after the photograph scrolls the page, so its scroll now is the one the diagnosis read right after the photograph.
        var scrollAfterThePhotograph = await tab.Page.EvaluateAsync<string>("() => String(scrollY)");
        var beforeThePhotograph = Drops(failure.Message).BeforeThePhotograph;

        AssertDrop(Drop, beforeThePhotograph, failure.Message);
        Assert.Contains($"scrollY 0 at the reading, 1100 before the photograph, {scrollAfterThePhotograph} after the photograph", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageThatChangesOnlyDuringThePhotographShowsTheChangeOnlyAfterIt()
    {
        await using var tab = await OpenAsync(Animated);
        _ = await tab.Page.EvaluateAsync<object>(AnimateOnHiding);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        var (beforeThePhotograph, afterThePhotograph) = Drops(failure.Message);

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        AssertDrop(0, beforeThePhotograph, failure.Message);
        AssertDrop(Drop, afterThePhotograph, failure.Message);
        Assert.Matches(DrawnLine(), failure.Message);
    }

    [Fact]
    public async Task AFailureToReadTheFontsThatDrawWhatMovedKeepsThePageThatChangedAndSaysSo()
    {
        await using var tab = await OpenAsync(Moving);
        _ = await tab.Page.EvaluateAsync<object>(MoveOnHiding);
        _ = await tab.Page.EvaluateAsync<object>(BreakMoved);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        AssertDrop(Drop, Drops(failure.Message).AfterThePhotograph, failure.Message);
        Assert.Contains("Drawn after the photograph with: [Elemento inventado: unknown (", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailureToListWhatMovedKeepsThePageThatChangedAndSaysSo()
    {
        await using var tab = await OpenAsync(Moving);
        _ = await tab.Page.EvaluateAsync<object>(MoveOnHiding);
        _ = await tab.Page.EvaluateAsync<object>(BreakMovedList);

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(Changed, failure.Message, StringComparison.Ordinal);
        AssertDrop(Drop, Drops(failure.Message).AfterThePhotograph, failure.Message);
        Assert.Contains("Drawn after the photograph with: [unknown (", failure.Message, StringComparison.Ordinal);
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
        _ = await tab.Page.EvaluateAsync<object>(ScrollDown);
        await tab.Page.Mouse.MoveAsync(PointerX, PointerY);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));
        var output = TestContext.Current.TestOutputHelper!.Output;

        Assert.Contains(FaintFailure, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Changed, failure.Message, StringComparison.Ordinal);
        Assert.Contains("Texto fraco de prova: box 20,", output, StringComparison.Ordinal);
        Assert.Contains("color 119,119,119 alpha 1", output, StringComparison.Ordinal);
        Assert.Contains("darkest 136,136,136 lightest 153,153,153", output, StringComparison.Ordinal);
        Assert.Contains("scrollY 1000 at the reading, 1000 at the photograph", output, StringComparison.Ordinal);
        Assert.DoesNotContain(PhotographBytes, output, StringComparison.Ordinal);
        Assert.True(File.Exists(PhotographIn(output)), "The photograph of the failure was not saved.");
    }

    [Fact]
    public async Task TheDiagnosisTellsTheScrollOfTheReadingFromTheScrollOfThePhotograph()
    {
        await using var tab = await OpenAsync(Faint);
        _ = await tab.Page.EvaluateAsync<object>(ScrollDown);
        _ = await tab.Page.EvaluateAsync<object>(ScrollOnHiding);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(FaintFailure, failure.Message, StringComparison.Ordinal);
        Assert.Contains("scrollY 1000 at the reading, 1100 at the photograph", TestContext.Current.TestOutputHelper!.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnErrorInsideTheDiagnosisKeepsTheFailureAsItWas()
    {
        await using var tab = await OpenAsync(Faint);
        _ = await tab.Page.EvaluateAsync<object>(BreakMatching);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(FaintFailure, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Changed, failure.Message, StringComparison.Ordinal);
        Assert.Contains("hover unknown (Error: made up) at the reading", TestContext.Current.TestOutputHelper!.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailureToReadTheDiagnosisBackKeepsTheFailureAsItWasAndSaysSo()
    {
        await using var tab = await OpenAsync(Faint);
        _ = await tab.Page.EvaluateAsync<object>(BreakDetails);

        var failure = await Assert.ThrowsAsync<EmptyException>(() => RealBackgroundContrast.AssertAaAsync(tab.Page));

        Assert.Contains(FaintFailure, failure.Message, StringComparison.Ordinal);
        Assert.Contains("The diagnosis failed: ", TestContext.Current.TestOutputHelper!.Output, StringComparison.Ordinal);
    }

    private static string PhotographIn(string output) => PhotographLine().Match(output).Groups[1].Value.Trim();

    /// <summary>How far the text went down from the reading to right before the photograph and to right after it, as the failure tells it.</summary>
    private static (decimal BeforeThePhotograph, decimal AfterThePhotograph) Drops(string message)
    {
        var move = MoveLine().Match(message);
        Assert.True(move.Success, $"The failure does not show the text that moved in its three moments: {message}");
        return (Y(2) - Y(1), Y(3) - Y(1));

        decimal Y(int group) => decimal.Parse(move.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>The drop of the text, exact to the hundredth the failure tells it in; a drop that is not the expected one fails with the whole message as proof.</summary>
    private static void AssertDrop(decimal expected, decimal actual, string message) =>
        Assert.True(actual == expected, string.Create(CultureInfo.InvariantCulture, $"The text went down {actual} px, not {expected}: {message}"));

    [GeneratedRegex("^Photograph of the failure: (.+)$", RegexOptions.Multiline)]
    private static partial Regex PhotographLine();

    /// <summary>The text that moved, with its box and its font as calculated, at the reading, right before the photograph and right after it.</summary>
    [GeneratedRegex(@"Texto que se move de prova: 20,([0-9.]+) [0-9.]+x[0-9.]+ \(monospace 16px 400/20px\) at the reading, "
        + @"Texto que se move de prova: 20,([0-9.]+) [0-9.]+x[0-9.]+ \(monospace 16px 400/20px\) before the photograph, "
        + @"Texto que se move de prova: 20,([0-9.]+) [0-9.]+x[0-9.]+ \(monospace 16px 400/20px\) after the photograph")]
    private static partial Regex MoveLine();

    /// <summary>A font of the platform, with the glyphs it drew, named for the text that moved; not an unknown one.</summary>
    [GeneratedRegex(@"Drawn after the photograph with: \[Texto que se move de prova: [^\]()]+ \([0-9]+ glyphs\)")]
    private static partial Regex DrawnLine();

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
