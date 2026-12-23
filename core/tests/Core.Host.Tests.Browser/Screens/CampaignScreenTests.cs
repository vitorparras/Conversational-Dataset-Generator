using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The campaign in a real Chromium: the curation declares, reviews and opens it without the mouse, the button of each step in sight on arrival, and every screen of the way is accessible in
/// both modes, on the desktop and on the phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class CampaignScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const int MostStops = 80;
    private const string Stop = "() => document.activeElement.id || document.activeElement.name || ''";

    [Fact]
    public async Task CampaignIsOpenedByKeyboardInTheFirstFold()
    {
        await using var tab = await DeclaringAsync();
        var page = tab.Page;
        await Expect(page.Locator("#conferir")).ToBeInViewportAsync(new() { Ratio = 1 });
        await Expect(page.Locator($"input[name={CampaignTyped.FormField}]").First).ToBeFocusedAsync();

        await FillAsync(page);
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = CampaignReviewScreen.Title })).ToBeVisibleAsync();
        await Expect(page.Locator("#abrir")).ToBeInViewportAsync(new() { Ratio = 1 });
        await ReachAsync(page, "abrir");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByText("Aberta em")).ToBeVisibleAsync();
        await page.Locator(".more > summary").ClickAsync();
        await Expect(page.GetByText("0,70")).ToBeVisibleAsync();
        Assert.Equal(ScreenPaths.Campaign, new Uri(page.Url).AbsolutePath);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task CampaignOpenAndClosedFitsTheFirstFoldOfANotebookWithItsAction(string named)
    {
        await using var tab = await DeclaringAsync();
        var page = tab.Page;
        await MediaMode.Named(named).ApplyAsync(page);
        await page.SetViewportSizeAsync(1366, 768);
        await FillAsync(page);
        await page.Locator("#conferir").ClickAsync();

        await page.Locator("#abrir").ClickAsync();
        await Expect(page.GetByText("Aberta em")).ToBeVisibleAsync();
        await AssertFitsTheFoldAsync(page, "Encerrar");

        _ = await page.GotoAsync(ScreenPaths.CampaignClose);
        await page.Locator("#encerrar").ClickAsync();
        await Expect(page.GetByText("Encerrada em")).ToBeVisibleAsync();
        await AssertFitsTheFoldAsync(page, "Declarar outra campanha");
    }

    [Theory]
    [InlineData(EmptyingPages.PhoneWidth)]
    [InlineData(320)]
    public async Task ActionsOfTheCampaignStayInSightOnThePhoneAndCoverNoFocus(int width)
    {
        await using var tab = await DeclaringAsync();
        var page = tab.Page;
        await FillAsync(page);
        await page.Locator("#conferir").ClickAsync();
        await page.Locator("#abrir").ClickAsync();
        await Expect(page.GetByText("Aberta em")).ToBeVisibleAsync();
        await page.SetViewportSizeAsync(width, EmptyingPages.PhoneHeight);
        await AssertInSightAsync(page, "Ver atribuição");

        _ = await page.GotoAsync(ScreenPaths.CampaignClose);
        await page.Locator("#encerrar").ClickAsync();
        await Expect(page.GetByText("Encerrada em")).ToBeVisibleAsync();
        await AssertInSightAsync(page, "Declarar outra campanha");
    }

    [Fact]
    public async Task EveryValueOfTheReviewStandsBesideItsTermOnTheDesk()
    {
        await using var tab = await DeclaringAsync();
        var page = tab.Page;
        await page.SetViewportSizeAsync(1366, 768);
        await FillAsync(page);
        await page.Locator("#conferir").ClickAsync();
        await Expect(page.Locator("#abrir")).ToBeInViewportAsync(new() { Ratio = 1 });

        var beside = await page.Locator(".facts__item").EvaluateAllAsync<bool[]>("found => found.map(one => one.children[0].getBoundingClientRect().right <= one.children[1].getBoundingClientRect().left)");

        Assert.NotEmpty(beside);
        Assert.DoesNotContain(false, beside);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task EveryScreenOfTheCampaignIsAccessible(string named)
    {
        var mode = MediaMode.Named(named);
        await using var tab = await DeclaringAsync();
        var page = tab.Page;
        await page.Locator("#conferir").ClickAsync();
        await Expect(page.Locator(".field__error").First).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "campanha-recusada");

        await FillAsync(page);
        await AssertAccessibleAsync(page, mode, "campanha-declarar");
        await page.Locator("#conferir").ClickAsync();
        await Expect(page.Locator("#abrir")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "campanha-conferir");

        await page.Locator("#abrir").ClickAsync();
        await Expect(page.GetByText("Aberta em")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "campanha-aberta");

        _ = await page.GotoAsync(ScreenPaths.CampaignClose);
        await Expect(page.Locator("#encerrar")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "campanha-encerrar");

        await page.Locator("#encerrar").ClickAsync();
        await Expect(page.GetByText("Encerrada em")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "campanha-encerrada");
    }

    /// <summary>The screen that declares, on the desktop, in a domain with items to annotate and no campaign open.</summary>
    private async Task<BrowserTab> DeclaringAsync()
    {
        _ = await reversal.Case.ConversationAsync("zqx mensagem um");
        await SeededCampaigns.CloseAsync(reversal.Host.Database.AppConnectionString, 1);
        return await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.CampaignNew);
    }

    /// <summary>Fills the declaration by the keyboard alone, from the field that has the focus, and stops on the last choice.</summary>
    private static async Task FillAsync(IPage page)
    {
        await page.Locator($"input[name={CampaignTyped.FormField}]").First.FocusAsync();
        await page.Keyboard.PressAsync("Space");
        await CheckAsync(page, CampaignTyped.WhoField);
        await TypeAsync(page, CampaignTyped.PairField, "0");
        await TypeAsync(page, CampaignTyped.FloorField, "0,70");
        await TypeAsync(page, CampaignTyped.RepeatField, "0");
        await TypeAsync(page, CampaignTyped.DaysField, "1");
        await CheckAsync(page, CampaignTyped.CountsField);
        await CheckAsync(page, CampaignTyped.SuggestionField);
        await CheckAsync(page, CampaignTyped.StopField);
    }

    private static async Task CheckAsync(IPage page, string field)
    {
        await ReachAsync(page, field);
        await page.Keyboard.PressAsync("Space");
    }

    private static async Task TypeAsync(IPage page, string field, string value)
    {
        await ReachAsync(page, field);
        await page.Keyboard.TypeAsync(value);
    }

    private static async Task ReachAsync(IPage page, string stop)
    {
        for (var pressed = 0; pressed < MostStops; pressed++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await page.EvaluateAsync<string>(Stop) == stop)
            {
                return;
            }
        }

        Assert.Fail($"The keyboard did not reach {stop}.");
    }

    /// <summary>The whole page, with every entry of the menu and what is folded still folded, ends before the fold, and so does its action.</summary>
    private static async Task AssertFitsTheFoldAsync(IPage page, string action)
    {
        await Expect(page.Locator("#cabecalho-menu .nav a:visible")).ToHaveCountAsync(14);
        await Expect(page.Locator(".more > summary")).ToBeInViewportAsync(new() { Ratio = 1 });
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = action, Exact = true })).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.Equal(0, await page.EvaluateAsync<int>(EmptyingPages.Overflow));
        Assert.InRange(await page.EvaluateAsync<int>("() => document.documentElement.scrollHeight"), 1, 768);
    }

    /// <summary>The main action is whole on the screen before anything scrolls, and what takes the focus above the bar is not under it.</summary>
    private static async Task AssertInSightAsync(IPage page, string action)
    {
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = action, Exact = true })).ToBeInViewportAsync(new() { Ratio = 1 });
        await page.Locator(".more > summary").FocusAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => document.activeElement.getBoundingClientRect().bottom <= document.querySelector('.actions--foot').getBoundingClientRect().top"));
        Assert.Equal(0, await page.EvaluateAsync<int>(EmptyingPages.Overflow));
    }

    private static async Task AssertAccessibleAsync(IPage page, MediaMode mode, string capture)
    {
        await ScreenAccessibility.AssertAccessibleAsync(page, mode, capture);
        await ModeCapture.SaveAsync(page, $"{mode.Slug}-celular", capture);
    }
}
