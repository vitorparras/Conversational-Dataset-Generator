using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The review of a sample with an item without the pseudonymized text and the refusal of its batch (issue 946) in a real Chromium: the item is marked so, no item after it offers the mark
/// and the approval is replaced by why it is not possible; the keyboard alone reaches the refusal beside the finding, sees what the refusal does and comes back without refusing; a refused
/// batch says so and offers nothing to do; a withheld item is named so and offers only the refusal at it; and the pages have no violation of WCAG 2.1 A and AA in the light and in
/// the dark and fit the width of a phone and of 1280 px. Every stop of the keyboard is read only after the focus reached it.
/// </summary>
[Trait("Category", "Browser")]
public sealed class SampleRefusalPieceTests(BrowserFixture browser, SampleReviewHostFixture review) : IClassFixture<SampleReviewHostFixture>
{
    private const string WithoutText = SampleReviewPieceCase.Review + "?e=sem-texto";
    private const string Refused = SampleReviewPieceCase.Review + "?e=recusada";
    private const string Refusal = SampleReviewPieceCase.Review + "/itens/2/sem-pseudonimizado";
    private const string Withheld = SampleReviewPieceCase.Review + "?e=retido";
    private const string WithheldRefusal = SampleReviewPieceCase.Review + "/itens/2/retido";
    private const string ReviewTitle = "Amostra do lote 41";
    private const string RefusalTitle = "Recusar o lote 41";
    private const string Back = "Voltar à amostra sem recusar";
    private const int MostStops = 20;
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";
    private const string FocusTheTitle = "() => { const title = document.querySelector('main h1'); title.setAttribute('tabindex', '-1'); title.focus(); }";
    private const string StopInMain =
        "() => { const stop = document.activeElement; if (!stop || !stop.closest('main')) { return ''; } return stop.id || stop.textContent.trim(); }";

    [Fact]
    public async Task TheItemWithoutTextIsMarkedAndOffersTheRefusalAndNoItemAfterItOffersTheMarkOrTheApproval()
    {
        await using var tab = await OpenAsync(WithoutText, ReviewTitle);

        await Expect(tab.Page.Locator(".mark--bad")).ToHaveTextAsync(new Regex("Sem pseudonimizado$"));
        await Expect(tab.Page.Locator("#recusar-2")).ToHaveTextAsync("Recusar: item sem pseudonimizado");
        await Expect(tab.Page.Locator("[id^=revisado-]")).ToHaveCountAsync(0);
        await Expect(tab.Page.Locator("#aprovar")).ToHaveCountAsync(0);
        await Expect(tab.Page.Locator(".empty-state__title")).ToHaveTextAsync("Aprovar não é possível.");
    }

    [Fact]
    public async Task TheKeyboardAloneReachesTheRefusalBesideTheFindingAndComesBackWithoutRefusing()
    {
        await using var tab = await OpenAsync(WithoutText, ReviewTitle);

        Assert.Equal(["achado-1", "achado-2", "recusar-2", "achado-3", "Como funciona"], await StopsInMainAsync(tab.Page));
        await PressTabAsync(tab.Page, 3);
        await Expect(tab.Page.Locator("#recusar-2")).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = RefusalTitle, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(".notice")).ToContainTextAsync("O item 2 da amostra não tem texto pseudonimizado");
        await Expect(tab.Page.Locator("main input[type=radio]")).ToHaveCountAsync(0);
        Assert.Equal(["recusar-lote", Back], await StopsInMainAsync(tab.Page));

        await PressTabAsync(tab.Page, 2);
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = Back })).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page).ToHaveURLAsync(new Regex("e=sem-texto$"));
        await Expect(tab.Page.Locator("#recusar-2")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task TheWithheldItemIsNamedSoOffersOnlyTheRefusalAtItAndItsConfirmationSaysTheBatchMustBeSentAgain()
    {
        await using var tab = await OpenAsync(Withheld, ReviewTitle);

        await Expect(tab.Page.Locator(".mark--bad")).ToHaveTextAsync(new Regex("Item retido$"));
        await Expect(tab.Page.Locator("#retido-2")).ToHaveTextAsync("Recusar o lote: item retido");
        await Expect(tab.Page.Locator("#achado-2, #recusar-2, [id^=revisado-], #aprovar")).ToHaveCountAsync(0);
        await tab.Page.Locator("#retido-2").ClickAsync();

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = RefusalTitle, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(".notice")).ToContainTextAsync("O lote inteiro é descartado, com todo o material enviado, e precisa ser reenviado.");
        await Expect(tab.Page.Locator("main form")).ToHaveAttributeAsync("action", WithheldRefusal);
    }

    [Fact]
    public async Task ARefusedBatchSaysWhoRefusedItAndOffersNothingToDo()
    {
        await using var tab = await OpenAsync(Refused, ReviewTitle);

        await Expect(tab.Page.Locator("main .status")).ToHaveTextAsync(new Regex("Recusado$"));
        await Expect(tab.Page.Locator("main details.more").First).ToContainTextAsync("Lote recusado por zqx-curadoria");
        await Expect(tab.Page.Locator("main details.more").First).ToContainTextAsync("o item 2 da amostra não tinha texto pseudonimizado");
        await Expect(tab.Page.GetByText("O lote já foi recusado.")).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("main form, main .actions a")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("Light", WithoutText, ReviewTitle, "revisao-sem-texto")]
    [InlineData("Dark", WithoutText, ReviewTitle, "revisao-sem-texto")]
    [InlineData("Light", Refused, ReviewTitle, "revisao-recusada")]
    [InlineData("Dark", Refused, ReviewTitle, "revisao-recusada")]
    [InlineData("Light", Refusal, RefusalTitle, "recusar")]
    [InlineData("Dark", Refusal, RefusalTitle, "recusar")]
    [InlineData("Light", Withheld, ReviewTitle, "revisao-retido")]
    [InlineData("Dark", Withheld, ReviewTitle, "revisao-retido")]
    [InlineData("Light", WithheldRefusal, RefusalTitle, "recusar-retido")]
    [InlineData("Dark", WithheldRefusal, RefusalTitle, "recusar-retido")]
    public async Task ThePagesHaveNoViolationOfWcagAAndAaInTheLightAndInTheDark(string name, string route, string title, string capture)
    {
        var mode = MediaMode.Named(name);
        await using var tab = await OpenAsync(route, title);
        await mode.ApplyAsync(tab.Page);

        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, mode, capture);
    }

    [Theory]
    [InlineData(WithoutText, ReviewTitle, 390, 844)]
    [InlineData(WithoutText, ReviewTitle, 1280, 800)]
    [InlineData(Refusal, RefusalTitle, 390, 844)]
    [InlineData(Refusal, RefusalTitle, 1280, 800)]
    public async Task ThePagesFitThePhoneAndTheDesktopWithoutScrollingSidewaysAndHaveNoViolation(string route, string title, int width, int height)
    {
        await using var tab = await OpenAsync(route, title);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = title, Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"{route}: the page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
    }

    /// <summary>The stops of the keyboard inside the content, from the title on, until the focus leaves it: the id of the stop or, without one, its text.</summary>
    private static async Task<List<string>> StopsInMainAsync(IPage page)
    {
        await FocusTheTitleAsync(page);
        var stops = new List<string>();
        var stop = "início";
        for (var press = 0; press < MostStops && stop.Length > 0; press++)
        {
            await page.Keyboard.PressAsync("Tab");
            stop = await page.EvaluateAsync<string>(StopInMain);
            stops.Add(stop);
        }

        return [.. stops.Where(reached => reached.Length > 0)];
    }

    /// <summary>Puts the focus on the title and waits for it to be there, so that no stop is counted from where the focus was before.</summary>
    private static async Task FocusTheTitleAsync(IPage page)
    {
        _ = await page.EvaluateAsync(FocusTheTitle);
        await Expect(page.Locator("main h1")).ToBeFocusedAsync();
    }

    /// <summary>From the title, the keyboard goes forward a number of stops.</summary>
    private static async Task PressTabAsync(IPage page, int stops)
    {
        await FocusTheTitleAsync(page);
        for (var press = 0; press < stops; press++)
        {
            await page.Keyboard.PressAsync("Tab");
        }
    }

    private async Task<BrowserTab> OpenAsync(string route, string title)
    {
        var tab = await ScreenSession.SignedInAsync(browser, review.Host, review.Host.Curator);
        try
        {
            _ = await tab.Page.GotoAsync(route);
            await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = title, Level = 1 })).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
