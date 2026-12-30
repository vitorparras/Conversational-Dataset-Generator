using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Fixtures;
using Core.Host.Tests.Browser.Trial;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The address of a screen once a region is swapped (issue 671, CA-3, decision 0051): a swap by a link or by a form of method GET that changes the page or the filter puts the state
/// in the address, going back and forward in the browser bring the region of that state back into the same document, a page opened by an address with the state shows it, and the
/// post of a form that swaps a region leaves the address as it was.
/// </summary>
[Trait("Category", "Browser")]
public sealed class RegionAddressTests(BrowserFixture browser)
{
    private const string SameDocument = "() => window.sameDocument === true";
    private const string FocusInRegion = "() => document.getElementById('lista').contains(document.activeElement)";

    // The next request of the layer gets nothing back, as when the network fails, without the browser logging a failed load the tab would refuse.
    private const string NoAnswerToTheNextRequest =
        "() => { const fetch = window.fetch; window.fetch = () => { window.fetch = fetch; return Promise.reject(new TypeError('no answer')); }; }";

    [Fact]
    public async Task Ca3TheSwapByLinkPutsThePageInTheAddressAndBackAndForwardBringTheRegionOfThatPageIntoTheSameDocument()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await MarkTheDocumentAsync(tab.Page);

        await tab.Page.Locator("#proxima").ClickAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?pagina=2"));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 2");
        await tab.Page.Locator("#proxima").ClickAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?pagina=3"));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 3");

        _ = await tab.Page.GoBackAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?pagina=2"));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 2");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusInRegion), "Going back left the focus outside the region that was brought back.");
        _ = await tab.Page.GoBackAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(TrialRoutes.List));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 1");
        _ = await tab.Page.GoForwardAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?pagina=2"));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 2");

        Assert.True(await tab.Page.EvaluateAsync<bool>(SameDocument), "The page was loaded again instead of the region being swapped.");
    }

    [Fact]
    public async Task Ca3TheSwapByAFormOfMethodGetPutsTheFilterInTheAddressAndBackBringsTheRegionOfBeforeIntoTheSameDocument()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await MarkTheDocumentAsync(tab.Page);

        await tab.Page.Locator("#filtro").FillAsync("ZQX-filtro");
        await tab.Page.Locator("#filtrar").ClickAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?filtro=ZQX-filtro"));
        await Expect(tab.Page.Locator("[data-filter]")).ToHaveTextAsync("Filtro: ZQX-filtro");

        _ = await tab.Page.GoBackAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(TrialRoutes.List));
        await Expect(tab.Page.Locator("[data-filter]")).ToHaveTextAsync("Filtro: nenhum");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusInRegion), "Going back left the focus outside the region that was brought back.");
        Assert.True(await tab.Page.EvaluateAsync<bool>(SameDocument), "The page was loaded again instead of the region being swapped.");
    }

    [Fact]
    public async Task Ca3AnAddressThatCarriesThePageAndTheFilterOpensTheListAsItSays()
    {
        await using var tab = await browser.OpenAsync($"{TrialRoutes.List}?pagina=3&filtro=ZQX-compartilhado");

        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 3");
        await Expect(tab.Page.Locator("[data-filter]")).ToHaveTextAsync("Filtro: ZQX-compartilhado");
        await Expect(tab.Page.Locator("#proxima")).ToHaveAttributeAsync("href", "?pagina=4&filtro=ZQX-compartilhado");
    }

    [Fact]
    public async Task Ca3ThePostOfAFormThatSwapsARegionLeavesTheAddressAsItWasAndAddsNothingToTheHistory()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.Trial);
        await MarkTheDocumentAsync(tab.Page);
        var history = await tab.Page.EvaluateAsync<int>("() => history.length");

        await tab.Page.Locator("#nome").FillAsync("operador-07");
        await tab.Page.Locator("#enviar").ClickAsync();

        await Expect(tab.Page.Locator("[data-saved]")).ToHaveTextAsync("Nome aceito: operador-07.");
        await Expect(tab.Page).ToHaveURLAsync(Ending(TrialRoutes.Trial));
        Assert.Equal(history, await tab.Page.EvaluateAsync<int>("() => history.length"));
        Assert.True(await tab.Page.EvaluateAsync<bool>(SameDocument), "The page was loaded again instead of the region being swapped.");
    }

    [Fact]
    public async Task ASwapThatAsksForTheAddressThePageHasAddsNothingToTheHistory()
    {
        await using var tab = await browser.OpenAsync($"{TrialRoutes.List}?filtro=ZQX-igual");
        await MarkTheDocumentAsync(tab.Page);
        var history = await tab.Page.EvaluateAsync<int>("() => history.length");

        await tab.Page.Locator("#filtrar").ClickAsync();

        await Expect(tab.Page.Locator("[data-page]")).ToBeFocusedAsync();
        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?filtro=ZQX-igual"));
        Assert.Equal(history, await tab.Page.EvaluateAsync<int>("() => history.length"));
        Assert.True(await tab.Page.EvaluateAsync<bool>(SameDocument), "The page was loaded again instead of the region being swapped.");
    }

    [Fact]
    public async Task ALinkWhoseSwapGetsNoAnswerIsFollowedAsAPlainLoad()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await MarkTheDocumentAsync(tab.Page);
        _ = await tab.Page.EvaluateAsync(NoAnswerToTheNextRequest);

        await tab.Page.Locator("#proxima").ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?pagina=2"));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 2");
        Assert.False(await tab.Page.EvaluateAsync<bool>(SameDocument), "The link was not followed as a plain load once its swap got no answer.");
    }

    [Fact]
    public async Task AFormOfMethodGetWhoseSwapGetsNoAnswerIsSentAsAPlainLoad()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await MarkTheDocumentAsync(tab.Page);
        _ = await tab.Page.EvaluateAsync(NoAnswerToTheNextRequest);

        await tab.Page.Locator("#filtro").FillAsync("ZQX-queda");
        await tab.Page.Locator("#filtrar").ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(Ending(@"\?filtro=ZQX-queda"));
        await Expect(tab.Page.Locator("[data-filter]")).ToHaveTextAsync("Filtro: ZQX-queda");
        Assert.False(await tab.Page.EvaluateAsync<bool>(SameDocument), "The form was not sent as a plain load once its swap got no answer.");
    }

    [Fact]
    public async Task GoingBackToASwapThatGetsNoAnswerLoadsTheAddressAgain()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await tab.Page.Locator("#proxima").ClickAsync();
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 2");
        await MarkTheDocumentAsync(tab.Page);
        _ = await tab.Page.EvaluateAsync(NoAnswerToTheNextRequest);

        _ = await tab.Page.GoBackAsync();

        await Expect(tab.Page).ToHaveURLAsync(Ending(TrialRoutes.List));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 1");
        Assert.False(await tab.Page.EvaluateAsync<bool>(SameDocument), "Going back did not load the address again once its swap got no answer.");
    }

    [Fact]
    public async Task AnAnswerThatCannotBeReadStopsTheWaitingOfTheRegionAndIsNotSentAgain()
    {
        await using var tab = await browser.OpenAsync(TrialRoutes.List);
        await MarkTheDocumentAsync(tab.Page);
        // Every request of the layer and every navigation the page starts are counted, and the body fails to be read only when the test says so, so the waiting is seen before it ends.
        _ = await tab.Page.EvaluateAsync(
            "() => { window.requests = 0; window.navigations = 0; navigation.addEventListener('navigate', () => { window.navigations++; }); "
            + "window.fetch = () => { window.requests++; return Promise.resolve({ redirected: false, url: location.href, "
            + "text: () => new Promise((_, reject) => { window.unreadable = () => reject(new TypeError('unreadable')); }) }); }; }");

        await tab.Page.Locator("#proxima").ClickAsync();
        await Expect(tab.Page.Locator("#lista")).ToHaveAttributeAsync("aria-busy", "true");
        _ = await tab.Page.EvaluateAsync("() => window.unreadable()");

        _ = await tab.Page.WaitForFunctionAsync("() => !document.getElementById('lista').hasAttribute('aria-busy')");
        await Expect(tab.Page).ToHaveURLAsync(Ending(TrialRoutes.List));
        await Expect(tab.Page.Locator("[data-page]")).ToHaveTextAsync("Página 1");
        Assert.Equal(1, await tab.Page.EvaluateAsync<int>("() => window.requests"));
        Assert.True(await tab.Page.EvaluateAsync<bool>("() => window.navigations === 0"), "The page started a navigation after an answer that could not be read.");
        Assert.True(await tab.Page.EvaluateAsync<bool>(SameDocument), "The page was loaded again after an answer that could not be read.");
    }

    private static async Task MarkTheDocumentAsync(IPage page) => _ = await page.EvaluateAsync("() => { window.sameDocument = true; }");

    private static Regex Ending(string end) => new(end + "$", RegexOptions.None, TimeSpan.FromSeconds(1));
}
