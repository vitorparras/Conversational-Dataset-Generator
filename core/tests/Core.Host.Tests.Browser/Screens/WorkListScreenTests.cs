using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The list of what a person has to annotate in a real Chromium, over the host with the real gates and the real route: reached from the start, paged and filtered by its address, and, at the
/// width of a phone, each item a block with the header of each cell, with nothing scrolling sideways and no violation of WCAG 2.1 A and AA.
/// </summary>
[Trait("Category", "Browser")]
public sealed class WorkListScreenTests(BrowserFixture browser, WorkListHostFixture work) : IClassFixture<WorkListHostFixture>
{
    private const string Rows = "[aria-labelledby=itens-titulo] tbody tr";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Fact]
    public async Task HomeLeadsToTheWorkList()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, work.Host, work.Host.Annotator);
        _ = await tab.Page.GotoAsync(ScreenPaths.Home);
        await Expect(tab.Page.GetByText($"Você tem {WorkListCase.Listed} itens a fazer, {WorkListCase.Drafted} com rascunho.")).ToBeVisibleAsync();

        await tab.Page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Link, new() { Name = WorkListScreen.Title }).ClickAsync();

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = WorkListScreen.Title, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page).ToHaveURLAsync(new Regex($"{ScreenPaths.WorkList}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task WorkListPagesAndFiltersByTheAddress()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, work.Host, work.Host.Annotator);
        _ = await tab.Page.GotoAsync(ScreenPaths.WorkList);
        await Expect(tab.Page.Locator(Rows)).ToHaveCountAsync(WorkListScreen.Size);

        await tab.Page.GetByRole(AriaRole.Link, new() { Name = "Próxima" }).ClickAsync();
        await Expect(tab.Page.Locator(Rows)).ToHaveCountAsync(WorkListCase.Listed - WorkListScreen.Size);
        await Expect(tab.Page).ToHaveURLAsync(new Regex($"{WorkListScreen.PageKey}=2$", RegexOptions.None, TimeSpan.FromSeconds(1)));

        await tab.Page.Locator("#filtro summary").ClickAsync();
        _ = await tab.Page.GetByLabel("Situação", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = WorkListScreen.Draft });
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Filtrar", Exact = true }).ClickAsync();
        await Expect(tab.Page.Locator(Rows)).ToHaveCountAsync(WorkListCase.Drafted);
        await Expect(tab.Page.Locator("p.status")).ToHaveTextAsync($"{WorkListCase.Drafted} itens com rascunho");
        var filtered = tab.Page.Url;

        _ = await tab.Page.GoBackAsync();
        await Expect(tab.Page.Locator(Rows)).ToHaveCountAsync(WorkListCase.Listed - WorkListScreen.Size);
        _ = await tab.Page.GotoAsync(filtered);
        await Expect(tab.Page.Locator(Rows)).ToHaveCountAsync(WorkListCase.Drafted);
    }

    [Fact]
    public async Task WorkListStacksAtThePhoneSize()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, work.Host, work.Host.Annotator);
        await tab.Page.SetViewportSizeAsync(390, 844);
        _ = await tab.Page.GotoAsync(ScreenPaths.WorkList);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = WorkListScreen.Title, Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);
        var labels = await tab.Page.Locator(Rows).First.Locator(":scope > *").EvaluateAllAsync<string[]>("(cells) => cells.map((cell) => getComputedStyle(cell, '::before').content)");

        Assert.Equal(["\"Item\"", "\"Forma\"", "\"Situação\""], labels);
        Assert.Equal("block", await tab.Page.Locator(Rows).First.EvaluateAsync<string>("(row) => getComputedStyle(row).display"));
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        await TargetSize.AssertTallEnoughAsync(tab.Page.Locator(Rows).First.GetByRole(AriaRole.Link));
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "celular", "lista-de-trabalho");
    }
}
