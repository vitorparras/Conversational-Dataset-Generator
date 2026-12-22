using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screens of the reversal of a marker (issues 614 and 615) in a real Chromium, over the host with the real gates, the real routes and the desk the root registers: the request is filled and
/// sent by the keyboard alone, with its button in the first fold of a phone and the menu folded there before the script arrives, another person of the curation opens it from the list and authorizes it by the keyboard, and whoever asked
/// confirms the revelation and reads the identity once, which going back does not show again (issues 105 and 616); every page has no
/// violation of WCAG 2.1 A and AA, in the light and in the dark, on 1280 px and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ReversalScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string Ask = "/reversao/pedir";
    private const string RevealWait = "Registrando a revelação. A identidade aparece em seguida, uma só vez.";
    private const string Scrolled = "() => window.scrollY";
    private const string FocusIsSeen =
        "() => { const s = getComputedStyle(document.activeElement); return document.activeElement.matches(':focus-visible') && s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0; }";

    /// <summary>Two lines, as a real request has: with one the buttons fit even with the block of who asked above them.</summary>
    private static readonly string TwoLines = string.Join(' ', Enumerable.Repeat("zqx", 45));

    [Fact]
    public async Task RequestFormIsFilledByKeyboardAndPassesTheAccessibilityCheck()
    {
        var (item, marker) = await reversal.Case.ItemAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, Ask);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-pedido");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-pedido");
        await CaptureAsync(tab.Page, "reversao-pedido");
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator("#item")).ToBeFocusedAsync();
        foreach (var typed in new[] { item.ToString(CultureInfo.InvariantCulture), marker, "30", "zqx-motivo-sintetico", "zqx-uso-sintetico" })
        {
            await tab.Page.Keyboard.TypeAsync(typed);
            await tab.Page.Keyboard.PressAsync("Tab");
        }

        Assert.Equal("enviar", await tab.Page.EvaluateAsync<string>("() => document.activeElement.id"));
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page).ToHaveURLAsync(new Regex("/reversao/meus-pedidos/[0-9]+\\?enviado$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { NameRegex = new Regex("^Pedido [0-9]+ enviado$", RegexOptions.None, TimeSpan.FromSeconds(1)), Level = 1 }))
            .ToBeVisibleAsync();
        await Expect(tab.Page.Locator(".status")).ToContainTextAsync("Aguarda autorização");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-enviado");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-enviado");
        await CaptureAsync(tab.Page, "reversao-enviado");

        _ = await tab.Page.GotoAsync("/reversao/meus-pedidos");
        await Expect(tab.Page.Locator(".rows a", new() { HasText = marker })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-meus-pedidos");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-meus-pedidos");
        await CaptureAsync(tab.Page, "reversao-meus-pedidos");
    }

    [Fact]
    public async Task SendButtonIsVisibleWithoutScrollingOnAPhone()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, Ask);
        await tab.Page.SetViewportSizeAsync(390, 844);
        _ = await tab.Page.ReloadAsync();

        var send = tab.Page.Locator("#enviar");
        await Expect(send).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.Equal(0, await tab.Page.EvaluateAsync<double>("() => window.scrollY"));
        var box = await send.BoundingBoxAsync() ?? throw new InvalidOperationException("The button of the request is not on the page.");
        Assert.True(box.Y + box.Height <= 844, $"The button ends at {box.Y + box.Height} px, past the 844 px of the first fold.");
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Space")]
    public async Task MenuIsFoldedAndThePageStaysAtTheTopOnAPhoneWhileTheScriptIsLate(string key)
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, Ask);
        await tab.Page.SetViewportSizeAsync(390, 844);
        var late = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await tab.Page.RouteAsync("**/screens/client.js", async route =>
        {
            await late.Task;
            await route.ContinueAsync();
        });

        _ = await tab.Page.ReloadAsync(new() { WaitUntil = WaitUntilState.Commit });
        await Expect(tab.Page.Locator("#item")).ToBeFocusedAsync();
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeHiddenAsync();
        var before = await tab.Page.EvaluateAsync<double>(Scrolled);
        late.SetResult();
        await tab.Page.WaitForLoadStateAsync(LoadState.Load);
        var after = await tab.Page.EvaluateAsync<double>(Scrolled);
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "false");
        await tab.Page.Locator("#cabecalho-abrir").PressAsync(key);

        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeVisibleAsync();
        Assert.Equal((0d, 0d), (before, after));
    }

    [Fact]
    public async Task MenuOpensOnAPhoneWhenTheScriptNeverArrives()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, Ask);
        await tab.Page.SetViewportSizeAsync(390, 844);
        await tab.DropFirstAsync("**/screens/client.js");
        _ = await tab.Page.ReloadAsync();
        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeHiddenAsync();

        await tab.Page.Locator("#cabecalho-abrir").ClickAsync();

        await Expect(tab.Page.Locator("#sair")).ToBeInViewportAsync(new() { Ratio = 1 });
        await Expect(tab.Page.Locator("#cabecalho-menu .header__account")).ToBeInViewportAsync(new() { Ratio = 1 });

        await tab.Page.Locator("#cabecalho-fechar").ClickAsync();

        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeHiddenAsync();
        await Expect(tab.Page.Locator("#cabecalho-fechar")).ToBeHiddenAsync();
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToBeInViewportAsync(new() { Ratio = 1 });
    }

    [Fact]
    public async Task MenuIsOpenWithEveryEntryInSightOnAPhoneWithoutScript()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, Ask);
        await tab.Page.SetViewportSizeAsync(390, 844);
        var devtools = await tab.Page.Context.NewCDPSessionAsync(tab.Page);
        _ = await devtools.SendAsync("Emulation.setScriptExecutionDisabled", new Dictionary<string, object> { ["value"] = true });

        _ = await tab.Page.ReloadAsync();

        var entries = await tab.Page.Locator("#cabecalho-menu a").CountAsync();
        Assert.NotEqual(0, entries);
        await Expect(tab.Page.Locator("#cabecalho-menu a:visible")).ToHaveCountAsync(entries);
        await Expect(tab.Page.Locator("#sair")).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task FiveRequestsOfTheListAndItsFilterFitTheFirstFoldOfANotebook()
    {
        await using var own = await ReversalCase.StartAsync(TestContext.Current.CancellationToken);
        for (var made = 0; made < 5; made++)
        {
            _ = await own.AskedAsync();
        }

        await using var tab = await EmptyingPages.OpenAsync(browser, own.Host, own.Host.Curator, "/reversao/meus-pedidos");
        await tab.Page.SetViewportSizeAsync(1366, 768);

        await Expect(tab.Page.Locator(".rows a")).ToHaveCountAsync(5);
        await Expect(tab.Page.Locator(".more > summary")).ToHaveTextAsync("Filtrar por situação");
        await Expect(tab.Page.Locator("#cabecalho-menu .nav a:visible")).ToHaveCountAsync(14);
        Assert.Equal((0d, 0), (await tab.Page.EvaluateAsync<double>(Scrolled), await tab.Page.EvaluateAsync<int>(EmptyingPages.Overflow)));
        var ends = await tab.Page.EvaluateAsync<double[]>("() => [...document.querySelectorAll('.rows a, .more > summary')].map(shown => shown.getBoundingClientRect().bottom)");
        Assert.Equal(6, ends.Length);
        Assert.All(ends, end => Assert.InRange(end, 1, 768));
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task AuthorizeAndDeclineFitTheFirstFoldOfANotebook(string mode)
    {
        await using var tab = await DecisionAsync(TwoLines);
        await MediaMode.Named(mode).ApplyAsync(tab.Page);

        await Expect(tab.Page.Locator("#autorizar")).ToHaveTextAsync("Autorizar");
        await Expect(tab.Page.Locator("#recusar")).ToHaveTextAsync("Recusar");
        await Expect(tab.Page.Locator("#cabecalho-menu .nav a:visible")).ToHaveCountAsync(14);
        Assert.Equal((0d, 0), (await tab.Page.EvaluateAsync<double>(Scrolled), await tab.Page.EvaluateAsync<int>(EmptyingPages.Overflow)));
        await AssertButtonsEndWithinAsync(tab.Page, 768);
        await CaptureAsync(tab.Page, "reversao-decisao-duas-linhas", MediaMode.Named(mode));
    }

    [Fact]
    public async Task AuthorizeAndDeclineFitTheFirstFoldOfANotebookWithTheDayRefused()
    {
        await using var tab = await DecisionAsync(TwoLines);

        await tab.Page.Locator("#validade").FillAsync("2020-01-01");
        await tab.Page.Locator("#autorizar").ClickAsync();

        await Expect(tab.Page.Locator("#validade-erro")).ToBeVisibleAsync();
        Assert.Equal(0d, await tab.Page.EvaluateAsync<double>(Scrolled));
        await AssertButtonsEndWithinAsync(tab.Page, 768);
        await CaptureAsync(tab.Page, "reversao-decisao-validade-recusada");
    }

    // A long request takes the buttons down by its own lines and by nothing else, and they are reached by scrolling.
    [Fact]
    public async Task LongRequestPushesTheButtonsOnlyByItsOwnLines()
    {
        await using var tab = await DecisionAsync(string.Join(' ', Enumerable.Repeat("zqxw", 105)));

        var lines = await tab.Page.EvaluateAsync<double[]>(
            "() => [...document.querySelectorAll('.facts dd')].slice(0, 2).map(text => Math.round(text.clientHeight / parseFloat(getComputedStyle(text).lineHeight)))");
        var line = await tab.Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.querySelector('.facts dd')).lineHeight)");
        Assert.All(lines, count => Assert.InRange(count, 4, 8));
        await AssertButtonsEndWithinAsync(tab.Page, 768 + (line * (lines.Sum() - 4)));
        await tab.Page.Keyboard.PressAsync("End");
        await Expect(tab.Page.Locator("#autorizar")).ToBeInViewportAsync(new() { Ratio = 1 });
        await Expect(tab.Page.Locator("#recusar")).ToBeInViewportAsync(new() { Ratio = 1 });
        await CaptureAsync(tab.Page, "reversao-decisao-quatro-linhas");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(320, 640)]
    public async Task DecisionFitsANarrowWidthWithoutScrollingSideways(int width, int height)
    {
        var (asked, _, _) = await reversal.Case.AskedAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Second, $"/reversao/autorizar/{asked}");
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator("#autorizar")).ToBeVisibleAsync();
        var overflow = await tab.Page.EvaluateAsync<int>(EmptyingPages.Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the {width} px it has.");
    }

    [Fact]
    public async Task AuthorizationIsConfirmedByKeyboardAndPassesTheAccessibilityCheck()
    {
        var (asked, _, _) = await reversal.Case.AskedAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Second, "/reversao/autorizar");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-pendentes");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-pendentes");
        await CaptureAsync(tab.Page, "reversao-pendentes");
        await tab.Page.SetViewportSizeAsync(1280, 800);

        await FocusAsync(tab.Page, $"(document.activeElement.getAttribute('href') || '').endsWith('/reversao/autorizar/{asked}')");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        await tab.Page.Keyboard.PressAsync("Enter");
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Pedido {asked}", Exact = true, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(".facts__item", new() { HasText = "Por que precisa" }).Locator("dd")).ToHaveTextAsync("zqx-motivo-sintetico");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-decisao");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-decisao");
        await CaptureAsync(tab.Page, "reversao-decisao");
        await tab.Page.SetViewportSizeAsync(1280, 800);

        await FocusAsync(tab.Page, "document.activeElement.id === 'autorizar'");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page).ToHaveURLAsync(new Regex($"/reversao/autorizar/{asked}\\?autorizado$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Pedido {asked} autorizado", Level = 1 })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-autorizado");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-autorizado");
        await CaptureAsync(tab.Page, "reversao-autorizado");
    }

    [Fact]
    public async Task RevelationIsReadByKeyboardAndPassesTheAccessibilityCheck()
    {
        var (request, item, marker) = await reversal.Case.AuthorizedAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, $"/reversao/meus-pedidos/{request}");
        await FocusAsync(tab.Page, $"(document.activeElement.getAttribute('href') || '').endsWith('/reversao/meus-pedidos/{request}/revelar')");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Revelar {marker}?", Exact = true, Level = 1 })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-confirmar");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-confirmar");
        await CaptureAsync(tab.Page, "reversao-confirmar");
        await FocusAsync(tab.Page, "document.activeElement.id === 'revelar'");
        Assert.True(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"{marker}, item {item}", Exact = true, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText(ReversalCase.Original, new() { Exact = true })).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-revelada");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-revelada");
        await CaptureAsync(tab.Page, "reversao-revelada");

        _ = await tab.Page.GoBackAsync();
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Pedido {request}", Exact = true, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(".status")).ToContainTextAsync(new Regex("Revelado em [0-9]{2}/[0-9]{2}/[0-9]{4}, [0-9]{2}:[0-9]{2}", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.DoesNotContain(ReversalCase.Original, await tab.Page.ContentAsync(), StringComparison.Ordinal);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "reversao-revelado");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "reversao-revelado");
    }

    [Fact]
    public async Task SecondSendOfRevealIsNotSentAndTheIdentityShows()
    {
        var (request, item, marker) = await reversal.Case.AuthorizedAsync();
        var confirm = $"/reversao/meus-pedidos/{request}/revelar";
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, confirm);
        _ = await tab.Page.AddInitScriptAsync(EntryScreenTests.SubmitRecorder);
        _ = await tab.Page.GotoAsync(confirm);
        var before = reversal.Case.Reveals;

        reversal.Case.HoldTheReveals();
        Task first;
        int whileWaiting;
        try
        {
            first = tab.Page.Locator("#revelar").ClickAsync();
            await reversal.Case.WaitForRevealsAsync(before + 1);
            await tab.Page.Keyboard.PressAsync("Enter");
            await Task.Delay(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);
            whileWaiting = reversal.Case.Reveals;
        }
        finally
        {
            reversal.Case.Release();
        }

        await first;

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"{marker}, item {item}", Exact = true, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText(ReversalCase.Original, new() { Exact = true })).ToBeVisibleAsync();
        var submits = await tab.Page.EvaluateAsync<string[][]>("() => JSON.parse(sessionStorage.getItem('submits') || '[]')");
        Assert.Equal(before + 1, whileWaiting);
        Assert.Equal(before + 1, reversal.Case.Reveals);
        Assert.Equal(2, submits.Length);
        Assert.Equal(["false", "true", RevealWait], submits[0]);
        Assert.Equal(["true", "true", RevealWait], submits[1]);
    }

    /// <summary>The page, on the common size of a notebook, that decides a request with the text given as its reason and its use.</summary>
    private async Task<BrowserTab> DecisionAsync(string text)
    {
        var (asked, _, _) = await reversal.Case.AskedAsync(text, text);
        var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Second, $"/reversao/autorizar/{asked}");
        await tab.Page.SetViewportSizeAsync(1366, 768);
        return tab;
    }

    private static async Task AssertButtonsEndWithinAsync(IPage page, double most)
    {
        var ends = await page.EvaluateAsync<double[]>("() => [...document.querySelectorAll('#autorizar, #recusar')].map(shown => shown.getBoundingClientRect().bottom)");
        Assert.Equal(2, ends.Length);
        Assert.All(ends, end => Assert.InRange(end, 1, most));
    }

    /// <summary>The page in the light on the phone and on the common width of a notebook, kept when the run asks for captures; the width of the checks comes back after.</summary>
    private static Task CaptureAsync(IPage page, string screen) => CaptureAsync(page, screen, MediaMode.Light);

    /// <summary>The same in the setting given, whose name the file takes.</summary>
    private static async Task CaptureAsync(IPage page, string screen, MediaMode mode)
    {
        await mode.ApplyAsync(page);
        foreach (var (width, height) in new[] { (390, 844), (1366, 768) })
        {
            await page.SetViewportSizeAsync(width, height);
            await ModeCapture.SaveAsync(page, string.Create(CultureInfo.InvariantCulture, $"{mode.Slug}-{width}x{height}"), screen);
        }

        await page.SetViewportSizeAsync(1280, 800);
    }

    /// <summary>Presses Tab until the condition holds of the element with the focus, past the stops of the header; fails with the stops it went through when it never does.</summary>
    private static async Task FocusAsync(IPage page, string condition)
    {
        var stops = new List<string>();
        for (var stop = 0; stop < HeaderStops.Count + 20; stop++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await page.EvaluateAsync<bool>($"() => {condition}"))
            {
                return;
            }

            stops.Add(await page.EvaluateAsync<string>("() => `${document.activeElement.tagName}#${document.activeElement.id}`"));
        }

        Assert.Fail($"The keyboard never reached what holds: {condition}. It went through {string.Join(", ", stops)}.");
    }
}
