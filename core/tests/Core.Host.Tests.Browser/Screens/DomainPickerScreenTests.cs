using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.People;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The selector of the domain of work in a real Chromium, over the host with the real gates and the grants of the table: a person with one domain sees no selector and works in it; a person
/// with two switches by the keyboard alone, the menu and the start change to the function of the domain chosen, and the page keeps no violation of WCAG 2.1 A and AA and the contrast
/// of AA at the width of a desk and of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class DomainPickerScreenTests(BrowserFixture browser, DomainWorkHostFixture work) : IClassFixture<DomainWorkHostFixture>
{
    [Fact]
    public async Task OneDomainShowsNoDomainPicker()
    {
        await using var tab = await SignedInAsync(work.Host.Curator);

        await Expect(tab.Page.Locator("#dominio")).ToHaveCountAsync(0);
        Assert.Equal([DomainWorkCase.CurationCaption], await tab.Page.Locator("nav .nav__link").AllInnerTextsAsync());
        await Expect(tab.Page.Locator("#inicio-dominio")).ToHaveTextAsync($"Você trabalha em {DomainWorkCase.Curated} como {PersonFunctions.Curation}.");
        await Expect(tab.Page.Locator(".facts dd").Last).ToHaveTextAsync("zqx-finalidade: os testes");
    }

    [Fact]
    public async Task DomainIsSwitchedByKeyboardAndPassesTheAccessibilityCheck()
    {
        await using var tab = await SignedInAsync(work.Host.Annotator);
        var picker = tab.Page.Locator("#dominio");
        await Expect(picker).ToHaveValueAsync(DomainWorkCase.Annotated);
        await Expect(tab.Page.Locator("#inicio-dominio")).ToHaveTextAsync($"Você trabalha em {DomainWorkCase.Annotated} como {DomainWorkCase.AnnotationCaption}.");
        await Expect(tab.Page.Locator("#inicio-dominios-legenda + thead + tbody th")).ToHaveTextAsync([DomainWorkCase.Annotated, DomainWorkCase.Curated]);
        var before = await tab.Page.Locator("nav .nav__link").AllInnerTextsAsync();

        await picker.FocusAsync();
        await tab.Page.Keyboard.PressAsync("ArrowDown");
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.Locator("#dominio-trocar")).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(picker).ToHaveValueAsync(DomainWorkCase.Curated);
        Assert.Equal([DomainWorkCase.AnnotationCaption], before);
        Assert.Equal([DomainWorkCase.CurationCaption], await tab.Page.Locator("nav .nav__link").AllInnerTextsAsync());
        await Expect(tab.Page.Locator("#inicio-dominio")).ToHaveTextAsync($"Você trabalha em {DomainWorkCase.Curated} como {PersonFunctions.Curation}.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
    }

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(320, 640, true)]
    public async Task DomainPickerKeepsTheContrastAtTheWidthOfADeskAndOfAPhone(int width, int height, bool behindTheMenu)
    {
        await using var tab = await SignedInAsync(work.Host.Annotator);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.ReloadAsync();

        // On a phone the picker is in the menu of the header, which opens by its button.
        if (behindTheMenu)
        {
            await tab.Page.Locator("#cabecalho-abrir").ClickAsync();
        }

        await Expect(tab.Page.Locator("#dominio")).ToBeVisibleAsync();
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
    }

    /// <summary>A page, in a context of its own, of a person who entered by the form, on the start page.</summary>
    private async Task<BrowserTab> SignedInAsync(string name)
    {
        var tab = await browser.OpenAtAsync(work.Host.Address, "/entrada");
        try
        {
            await tab.Page.Locator("#entrada-nome").FillAsync(name);
            await tab.Page.Locator("#entrada-senha").FillAsync(work.Host.Password);
            await tab.Page.Locator("#entrar").ClickAsync();
            await Expect(tab.Page.Locator("#sair")).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
