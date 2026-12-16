using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The report of personal data in a real Chromium: who annotates makes it with the keyboard alone, in the place of the text and with the marks of the form as they were, and who curates
/// the domain opens the span by a button and confirms or rejects the report on a page of its own.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ReportScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string Category = "#categoria-zqx-cat-a";

    [Fact]
    public async Task ReportIsMadeByKeyboardFromTheAnnotationScreen()
    {
        await using var tab = await OpenAsync();
        var page = tab.Page;
        var kept = await page.RunAndWaitForResponseAsync(() => page.Locator(Category).CheckAsync(), response => response.Request.Method == "PUT");
        Assert.Equal(204, kept.Status);

        await page.Locator("#relatar").FocusAsync();
        await page.Keyboard.PressAsync("Enter");

        var region = page.GetByRole(AriaRole.Region, new() { Name = ReportRegion.Title });
        var sentences = region.GetByRole(AriaRole.Checkbox);
        await Expect(sentences).ToHaveCountAsync(2);
        await Expect(page.Locator(Category)).ToBeCheckedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "anotacao-relato");
        await sentences.Nth(1).FocusAsync();
        await page.Keyboard.PressAsync("Space");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Space");
        await Expect(region.GetByRole(AriaRole.Radio, new() { Name = "Nome ou apelido" })).ToBeCheckedAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(region.GetByRole(AriaRole.Button, new() { Name = "Enviar relato" })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByText(ReportRegion.Sent)).ToBeVisibleAsync();
        await Expect(page.Locator(Category)).ToBeCheckedAsync();
        await Expect(region).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ReportWithNoMotiveComesBackWithItsSentenceMarked()
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator("#relatar").ClickAsync();
        await Sentence(tab.Page, 1).CheckAsync();

        await tab.Page.Locator("#relato-enviar").ClickAsync();

        await Expect(tab.Page.GetByText(ReportRegion.MotiveMissing)).ToBeVisibleAsync();
        await Expect(Sentence(tab.Page, 1)).ToBeCheckedAsync();
        await Expect(tab.Page.GetByRole(AriaRole.Radio, new() { Name = "Nome ou apelido" })).ToBeFocusedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-relato-recusado");
    }

    [Fact]
    public async Task RejectionAsksConfirmationOnItsOwnPage()
    {
        await SendAsync(2);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Reports);
        var page = tab.Page;
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "relatos-fila");
        await page.Locator("[aria-labelledby=relatos-tabela-legenda] tbody th a").Last.ClickAsync();
        await Expect(page.Locator("mark")).ToHaveCountAsync(0);
        await page.Locator("#abrir-trecho").ClickAsync();
        await Expect(page.Locator("mark")).ToHaveTextAsync("zqx frase dois.");
        await Expect(page.Locator($"#{ReportScreen.TextAnchor}")).ToBeFocusedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Dark, "relato-trecho");

        await page.Locator("#rejeitar").ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = ReportRejectionScreen.Title, Level = 1 })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "relato-rejeitar");
        await page.Locator("#rejeitar").ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex($"{ScreenPaths.Reports}\\?{ReportsScreen.RejectedMark}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(page.GetByText(ReportsScreen.RejectedNote)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ConfirmationSaysWhatWillBeAffectedAndPassesTheAccessibilityCheck()
    {
        await using var tab = await AskedToConfirmAsync(2);
        var page = tab.Page;

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = ReportConfirmationScreen.Title, Level = 1 })).ToBeVisibleAsync();
        await Expect(page.Locator("mark")).ToHaveTextAsync("zqx frase dois.");
        await Expect(page.GetByText("Nenhuma anotação de trecho fica desatualizada")).ToBeVisibleAsync();
        await Expect(page.Locator("p.status")).ToContainTextAsync("não se desfaz");
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "relato-confirmar");
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Dark, "relato-confirmar");
        await page.GetByLabel("Entra no lugar").SelectOptionAsync("lugar");
        await page.GetByRole(AriaRole.Button, new() { Name = "Substituir" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex($"{ScreenPaths.Reports}\\?{ReportsScreen.ConfirmedMark}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(page.GetByText(ReportsScreen.ConfirmedNote)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ConfirmationOfTwoSpansNamesTheFieldOfEachAndPassesTheAccessibilityCheck()
    {
        await using var tab = await AskedToConfirmAsync(1, 2);
        var page = tab.Page;

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = ReportConfirmationScreen.SeveralTitle, Level = 1 })).ToBeVisibleAsync();
        await Expect(page.Locator("mark")).ToHaveTextAsync(["zqx frase um.", "zqx frase dois."]);
        await Expect(page.GetByLabel("Entra no lugar do trecho 1")).ToBeVisibleAsync();
        await Expect(page.GetByLabel("Entra no lugar do trecho 2")).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "relato-confirmar-trechos");
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Dark, "relato-confirmar-trechos");
    }

    private static ILocator Sentence(IPage page, int at) => page.Locator($"input[name={ReportRegion.PieceField}][value$=':{at.ToString(CultureInfo.InvariantCulture)}']");

    /// <summary>The screen of an item of two sentences, opened by who annotates it.</summary>
    private async Task<BrowserTab> OpenAsync()
    {
        var items = await reversal.Case.ConversationAsync("zqx frase um. zqx frase dois.");
        return await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
    }

    /// <summary>The page that asks whether to replace the sentences given, which a report of who annotates has just named, opened by who curates.</summary>
    private async Task<BrowserTab> AskedToConfirmAsync(params int[] sentences)
    {
        await SendAsync(sentences);
        var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Reports);
        await tab.Page.Locator("[aria-labelledby=relatos-tabela-legenda] tbody th a").Last.ClickAsync();
        await tab.Page.Locator("#abrir-trecho").ClickAsync();
        await tab.Page.Locator("#confirmar").ClickAsync();
        return tab;
    }

    private async Task SendAsync(params int[] sentences)
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator("#relatar").ClickAsync();
        foreach (var sentence in sentences)
        {
            await Sentence(tab.Page, sentence).CheckAsync();
        }

        await tab.Page.GetByRole(AriaRole.Radio, new() { Name = "Lugar descrito" }).CheckAsync();
        await tab.Page.Locator("#relato-enviar").ClickAsync();
        await Expect(tab.Page.GetByText(ReportRegion.Sent)).ToBeVisibleAsync();
    }
}
