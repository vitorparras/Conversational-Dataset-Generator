using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The grants of the own account (#596) in a real Chromium, over the host with the real gates and the source of grants of production: on the width of a phone each grant is a block with
/// the header of each cell, the table does not scroll sideways, the situation reads in words, and the page has no violation of WCAG 2.1 A and AA; at 320 px and at a zoom of 200% the page
/// does not scroll sideways, the table keeps its rows, headers and cells for a reader of screens, and the text keeps the contrast of AA.
/// </summary>
[Trait("Category", "Browser")]
public sealed class AccountGrantsScreenTests(BrowserFixture browser, AccountHostFixture account) : IClassFixture<AccountHostFixture>
{
    private const string Rows = "[aria-labelledby=concessoes-titulo] tbody tr";
    private const int PhoneWidth = 390;
    private const int PhoneHeight = 844;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task AccountGrantsStackAtThePhoneSizeAndPassTheAccessibilityCheck()
    {
        var person = await account.Case.AddPersonAsync();
        await account.Case.GrantAsync(person);
        await using var tab = await ScreenSession.SignedInAsync(browser, account.Host, person);
        await tab.Page.SetViewportSizeAsync(PhoneWidth, PhoneHeight);

        _ = await tab.Page.GotoAsync("/minha-conta");

        var rows = tab.Page.Locator(Rows);
        await Expect(rows).ToHaveCountAsync(2);
        await Expect(rows.Locator("td:last-child")).ToHaveTextAsync([new Regex("Vigente$", RegexOptions.None, Timeout), new Regex("Vencida em \\d{2}/\\d{2}/\\d{4}$", RegexOptions.None, Timeout)]);
        var labels = await rows.First.Locator("> *").EvaluateAllAsync<string[]>("(cells) => cells.map((cell) => getComputedStyle(cell, '::before').content)");
        var sideways = await tab.Page.Locator("#concessoes-tabela-legenda")
            .EvaluateAsync<int>("(caption) => { const region = caption.closest('.data-table'); return region.scrollWidth - region.clientWidth; }");
        Assert.Equal(["\"Domínio\"", "\"Função\"", "\"Até\"", "\"Finalidade\"", "\"Termo\"", "\"Situação\""], labels);
        Assert.Equal("block", await rows.First.EvaluateAsync<string>("(row) => getComputedStyle(row).display"));
        Assert.True(sideways <= 0, $"The table of the grants scrolls {sideways} px sideways on the phone.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
    }

    /// <summary>The narrowest width of WCAG 2.1 (1.4.10, 320 px), and a desk of 1280 px at a zoom of 200%, which leaves 640 px to the page and keeps the table a table.</summary>
    [Theory]
    [InlineData(320, 640)]
    [InlineData(640, 400)]
    public async Task AccountGrantsReadAt320PxAndAtAZoomOf200WithTheContrastOfAa(int width, int height)
    {
        var person = await account.Case.AddPersonAsync();
        await account.Case.GrantAsync(person);
        await using var tab = await ScreenSession.SignedInAsync(browser, account.Host, person);
        await tab.Page.SetViewportSizeAsync(width, height);

        _ = await tab.Page.GotoAsync("/minha-conta");

        var read = tab.Page.GetByRole(AriaRole.Table, new() { Name = "Seus acessos por domínio" });
        await Expect(read.GetByRole(AriaRole.Rowheader)).ToHaveCountAsync(2);
        await Expect(read.GetByRole(AriaRole.Cell)).ToHaveCountAsync(10);
        var overflow = await tab.Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the {width} px it has.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
    }
}
