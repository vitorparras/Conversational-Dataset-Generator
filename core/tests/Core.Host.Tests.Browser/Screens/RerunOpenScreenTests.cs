using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The situation of the rerun (issue 97) with a request open to the version in force, in a real Chromium and in a host of its own, since the item it adds would change the counts of the other screens:
/// with no item outside the request it only links to it, and with one accepted after it, it counts the item and offers to queue it; both have no violation of WCAG 2.1 A and AA, in the light and in
/// the dark, on 1280 px and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class RerunOpenScreenTests(BrowserFixture browser, RerunHostFixture rerun) : IClassFixture<RerunHostFixture>
{
    [Fact]
    public async Task OpenRerunWithAndWithoutANewItemPassesTheAccessibilityCheck()
    {
        await rerun.Case.OpenAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, rerun.Host, rerun.Host.Curator, "/sanitizacao");
        await Expect(tab.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Há uma reexecução aberta para a versão em uso." })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#reexecutar")).ToHaveCountAsync(0);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reexecucao-aberta");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reexecucao-aberta");

        await rerun.Case.AcceptedLaterAsync();
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator(".facts__item", new() { HasText = "Itens novos, fora da reexecução aberta" }).Locator("dd")).ToHaveTextAsync("1");
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Reexecutar 1 item" })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reexecucao-aberta-item-novo");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reexecucao-aberta-item-novo");
    }
}
