using System.Text.RegularExpressions;
using Core.Host.Screens;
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
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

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
        await Expect(Changed(tab)).ToHaveCountAsync(0);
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
        await Expect(Changed(tab)).ToContainTextAsync($"{ScreenFrame.ChosenCaption} {DomainWorkCase.Curated}.");
        await Expect(tab.Page).ToHaveTitleAsync(new Regex($"^{ScreenFrame.ChosenCaption} {DomainWorkCase.Curated} · ", RegexOptions.None, Patience));
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
    }

    [Fact]
    public async Task DomainPickerWrappedUnderTheNameStaysOnTheRightOnADesk()
    {
        await using var tab = await SignedInAsync(work.Host.Annotator);
        await tab.Page.SetViewportSizeAsync(660, 800);
        _ = await tab.Page.GotoAsync($"/?dominio={DomainWorkCase.Curated}");

        // Every line of the header ends at its right edge: a line that wrapped under the name starts nowhere but after free space.
        var gaps = await tab.Page.EvaluateAsync<double[]>("""
            () => {
                const header = document.querySelector('.header');
                const style = getComputedStyle(header);
                const edge = header.getBoundingClientRect().right - parseFloat(style.paddingRight);
                const pieces = [...document.querySelectorAll('.header > *, .header__menu > *')]
                    .filter(piece => !piece.matches('.header__menu, .nav, .header__name, .header__toggle, .header__close, .header__demo') && piece.getClientRects().length > 0)
                    .map(piece => piece.getBoundingClientRect());
                const lines = new Map();
                for (const box of pieces) {
                    const top = Math.round(box.top);
                    lines.set(top, Math.max(lines.get(top) ?? 0, box.right));
                }
                return [...lines.values()].map(right => Math.round(edge - right));
            }
            """);

        await Expect(tab.Page.Locator("#dominio")).ToHaveValueAsync(DomainWorkCase.Curated);
        Assert.True(await tab.Page.Locator("form.domain").EvaluateAsync<bool>("form => form.getBoundingClientRect().top > document.querySelector('.header__name').getBoundingClientRect().bottom"));
        Assert.All(gaps, gap => Assert.InRange(gap, -1, 1));
    }

    // On a phone the selector folds with the menu, and the domain of work is still said in words beside the name, within the width of the screen and with the contrast of AA.
    [Fact]
    public async Task ActiveDomainIsVisibleWithTheMenuClosedAtThePhoneSize()
    {
        await using var tab = await SignedInAsync(work.Host.Annotator);
        await tab.Page.SetViewportSizeAsync(320, 640);
        _ = await tab.Page.ReloadAsync();
        var said = tab.Page.Locator("#cabecalho-dominio");

        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(tab.Page.Locator("#dominio")).ToBeHiddenAsync();
        await Expect(said).ToBeVisibleAsync();
        await Expect(said).ToHaveTextAsync($"Domínio: {DomainWorkCase.Annotated}");
        Assert.True(await tab.Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        await RealBackgroundContrast.AssertAaAsync(tab.Page);

        await tab.Page.Locator("#cabecalho-abrir").ClickAsync();

        await Expect(tab.Page.Locator("#dominio")).ToBeVisibleAsync();
        await Expect(said).ToBeHiddenAsync();
    }

    // Opened by the address, as it is when the script does not arrive, the menu shows the selector, and the words give it the place.
    [Fact]
    public async Task ActiveDomainIsSaidOnceInTheMenuOfAPhoneWhenTheScriptNeverArrives()
    {
        await using var tab = await SignedInAsync(work.Host.Annotator);
        await tab.Page.SetViewportSizeAsync(390, 844);
        await tab.DropFirstAsync("**/screens/client.js");
        _ = await tab.Page.ReloadAsync();
        var said = tab.Page.Locator("#cabecalho-dominio");
        await Expect(said).ToBeVisibleAsync();

        await tab.Page.Locator("#cabecalho-abrir").ClickAsync();

        await Expect(tab.Page.Locator("#dominio")).ToBeVisibleAsync();
        await Expect(said).ToBeHiddenAsync();
    }

    // With one domain there is nothing to choose: the domain is said in words, on a desk and on a phone with the menu folded, and no selector appears.
    [Fact]
    public async Task SingleDomainIsShownAsText()
    {
        await using var tab = await SignedInAsync(work.Host.Curator);
        var said = tab.Page.Locator("p#cabecalho-dominio");

        await Expect(said).ToHaveTextAsync($"Domínio: {DomainWorkCase.Curated}");
        await Expect(said).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#dominio")).ToHaveCountAsync(0);

        await tab.Page.SetViewportSizeAsync(320, 640);
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(said).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#dominio")).ToHaveCountAsync(0);
    }

    private static ILocator Changed(BrowserTab tab) => tab.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = ScreenFrame.ChosenCaption });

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
