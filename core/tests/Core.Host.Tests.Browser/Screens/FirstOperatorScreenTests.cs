using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>The first person made by the screen (issue 759) in a real Chromium: from the entry, with the code, to the first session, in the first fold and with no violation of WCAG.</summary>
[Trait("Category", "Browser")]
public sealed class FirstOperatorScreenTests(BrowserFixture browser)
{
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Ca1TheFormHasNoViolationEmptyAndRefusedAndFitsTheFirstFold(string name)
    {
        var mode = MediaMode.Named(name);
        await using var entry = await EntryCase.StartAsync(withPerson: false, TestContext.Current.CancellationToken);
        await using var tab = await browser.OpenAtAsync(entry.Address, "/primeira-pessoa");
        await mode.ApplyAsync(tab.Page);

        foreach (var (width, height) in new[] { (390, 844), (1366, 768) })
        {
            await tab.Page.SetViewportSizeAsync(width, height);
            await ModeCapture.SaveAsync(tab.Page, $"{mode.Slug}-{width}", "primeira-pessoa");
        }

        await Expect(tab.Page.Locator("#primeira-codigo")).ToBeFocusedAsync();
        await Expect(tab.Page.Locator("#criar-primeira")).ToBeInViewportAsync(new() { Ratio = 1 });
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);

        await FillAsync(tab.Page, entry, "zqx-outro-codigo");
        await tab.Page.Locator("#criar-primeira").ClickAsync();
        await Expect(tab.Page.GetByText("O código não confere")).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#primeira-nome")).ToHaveValueAsync(entry.Name);
        await Expect(tab.Page.Locator("#primeira-codigo")).ToHaveValueAsync(string.Empty);
        await Expect(tab.Page.Locator("#primeira-codigo")).ToBeFocusedAsync();
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, mode, "primeira-pessoa-recusa");
    }

    [Fact]
    public async Task Ca1FromTheEntryThePersonWithTheCodeRegistersAndEnters()
    {
        await using var entry = await EntryCase.StartAsync(withPerson: false, TestContext.Current.CancellationToken);
        await using var tab = await browser.OpenAtAsync(entry.Address, "/entrada");

        await tab.Page.GetByRole(AriaRole.Link, new() { Name = "Criar a primeira pessoa da administração técnica" }).ClickAsync();
        await FillAsync(tab.Page, entry, entry.Code);
        await tab.Page.Locator("#criar-primeira").ClickAsync();
        await Expect(tab.Page.Locator("#entrada-nome")).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("Cadastro vazio")).ToHaveCountAsync(0);
        await tab.Page.Locator("#entrada-nome").FillAsync(entry.Name);
        await tab.Page.Locator("#entrada-senha").FillAsync(entry.Password);
        await tab.Page.Locator("#entrar").ClickAsync();

        await Expect(tab.Page.Locator("#sair")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Ca1ARefusalOfAnotherFieldPutsTheFocusOnThatField()
    {
        await using var entry = await EntryCase.StartAsync(withPerson: false, TestContext.Current.CancellationToken);
        await using var tab = await browser.OpenAtAsync(entry.Address, "/primeira-pessoa");

        await FillAsync(tab.Page, entry, entry.Code);
        await tab.Page.Locator("#primeira-repetida").FillAsync("zqx-outra");
        await tab.Page.Locator("#criar-primeira").ClickAsync();

        await Expect(tab.Page.Locator("#primeira-repetida")).ToBeFocusedAsync();
    }

    private static async Task FillAsync(IPage page, EntryCase entry, string code)
    {
        await page.Locator("#primeira-codigo").FillAsync(code);
        await page.Locator("#primeira-nome").FillAsync(entry.Name);
        await page.Locator("#primeira-senha").FillAsync(entry.Password);
        await page.Locator("#primeira-repetida").FillAsync(entry.Password);
    }
}
