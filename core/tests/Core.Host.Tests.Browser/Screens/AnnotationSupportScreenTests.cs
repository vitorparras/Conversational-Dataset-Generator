using System.Collections.Concurrent;
using System.Globalization;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The support of the annotation in a real Chromium: a piece of the text is marked and removed with the keyboard alone, what is marked reads without colour, and the Enter key in the form
/// still records with a piece in the list. A region changes only after the mark on its way arrived.
/// </summary>
[Trait("Category", "Browser")]
public sealed class AnnotationSupportScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string FirstCategory = "#categoria-zqx-cat-a";

    private const string LineOfTheWords = "label => getComputedStyle(label.querySelector('span')).textDecorationLine";

    private const int NoContent = 204;

    // In milliseconds, what the layer gives a sending.
    private const int SendingLimit = 10_000;

    // Five messages, the last alone in the second block.
    private static readonly string[] TwoBlocks = [.. Enumerable.Repeat("zqx frase um. zqx frase dois.", 5)];

    private static readonly string[] Messages = ["zqx frase um. zqx frase dois.", "zqx mensagem dois"];

    [Fact]
    public async Task SupportIsMarkedAndRemovedByKeyboard()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;
        var heading = tab.Page.Locator($"#{SupportList.HeadingId}");

        await MarkAsync(tab.Page, item, sentence: 2);
        await Expect(Box(tab.Page, item, sentence: 2)).ToBeCheckedAsync();
        await RefreshAsync(tab.Page);
        await Expect(heading).ToBeFocusedAsync();
        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 2"]);

        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(Rows(tab.Page).GetByRole(AriaRole.Button, new() { Name = $"Tirar item {item}, frase 2" })).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByText(SupportList.Whole)).ToBeVisibleAsync();
        await Expect(heading).ToBeFocusedAsync();
        await Expect(Rows(tab.Page)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task SupportIsNotOnlyColour()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;

        await MarkAsync(tab.Page, item, sentence: 1);
        await RefreshAsync(tab.Page);

        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 1"]);
        await Expect(Box(tab.Page, item, sentence: 1)).ToBeCheckedAsync();
        Assert.Equal("underline", await Label(tab.Page, item, sentence: 1).EvaluateAsync<string>(LineOfTheWords));
        Assert.Equal("none", await Label(tab.Page, item, sentence: 2).EvaluateAsync<string>(LineOfTheWords));
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-apoio");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-apoio");
    }

    [Fact]
    public async Task EnterInTheFormStillRecordsWithAPieceInTheList()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;
        await MarkAsync(tab.Page, item, sentence: 1);
        await RefreshAsync(tab.Page);
        await Expect(Rows(tab.Page)).ToHaveCountAsync(1);

        await tab.Page.Locator(FirstCategory).CheckAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByText("Escolha a principal, ou o empate entre as marcadas.")).ToBeVisibleAsync();
        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 1"]);
    }

    [Fact]
    public async Task RegionChangesOnlyAfterTheMarkOnItsWayArrived()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new ConcurrentQueue<string>();
        tab.Page.Request += (_, request) => sent.Enqueue(request.Method);
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await held.Task;
            await route.ContinueAsync();
        });
        await Box(tab.Page, item, sentence: 1).CheckAsync();
        await Box(tab.Page, item, sentence: 2).CheckAsync();
        await RefreshAsync(tab.Page);

        held.SetResult();

        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 1", $"item {item}, frase 2"]);
        Assert.Equal(["PUT", "PUT", "GET"], sent);
    }

    [Fact]
    public async Task OfTwoRegionsAskedMeanwhileTheLastChangesAndNoneStaysWaiting()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await held.Task;
            await route.ContinueAsync();
        });
        await Box(tab.Page, item, sentence: 1).CheckAsync();
        await tab.Page.Locator("#criterios").ClickAsync();
        await RefreshAsync(tab.Page);

        held.SetResult();

        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 1"]);
        await Expect(tab.Page.Locator("[data-region][aria-busy]")).ToHaveCountAsync(0);
        await Expect(Box(tab.Page, item, sentence: 1)).ToBeCheckedAsync();
    }

    [Fact]
    public async Task RegionStaysWithItsMarksWhenTheConnectionIsDown()
    {
        var (tab, item) = await OpenBlockAsync();
        await using var opened = tab;
        await tab.DisconnectAsync();
        await tab.RunAndWaitForTheDropAsync(() => Box(tab.Page, item, sentence: 1).CheckAsync());
        await RefreshAsync(tab.Page);
        await Expect(tab.Page.GetByText(MarkingForm.Disconnected)).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("[data-region][aria-busy]")).ToHaveCountAsync(0);
        await Expect(Box(tab.Page, item, sentence: 1)).ToBeCheckedAsync();

        _ = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.Context.SetOfflineAsync(false), response => response.Request.Method == "PUT");
        await RefreshAsync(tab.Page);

        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {item}, frase 1"]);
        await Expect(tab.Page.GetByText(MarkingForm.Disconnected)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task MarksOfTwoBlocksAreAllKeptWithTheSwapBetweenThemOnItsWay()
    {
        var items = await reversal.Case.ConversationAsync(TwoBlocks);
        await using var tab = await OpenBlockOfAsync(items);
        var (first, last) = (NameOf(items[0]), NameOf(items[^1]));
        var (swap, drafts) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        await tab.Page.RouteAsync($"**{ScreenPaths.MarkingItemOf(items[0])}", async route =>
        {
            await swap.Task;
            await route.ContinueAsync();
        });
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await drafts.Task;
            await route.ContinueAsync();
        });
        await NextBlock(tab.Page).ClickAsync();
        await Box(tab.Page, first, sentence: 1).CheckAsync();
        await Box(tab.Page, first, sentence: 2).CheckAsync();
        swap.SetResult();
        await Box(tab.Page, last, sentence: 2).CheckAsync();

        await RefreshAsync(tab.Page);
        drafts.SetResult();

        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {first}, frase 1", $"item {first}, frase 2", $"item {last}, frase 2"]);
    }

    [Fact]
    public async Task RegionChangesWhenTheSendingPassesItsLimitAndTheMarkGoesWithTheNextOne()
    {
        var items = await reversal.Case.ConversationAsync(TwoBlocks);
        await using var tab = await OpenBlockOfAsync(items);
        var (first, last) = (NameOf(items[0]), NameOf(items[^1]));
        await tab.Page.Clock.InstallAsync();
        await tab.Page.RouteAsync("**/rascunho", _ => { }, new() { Times = 1 });
        await Box(tab.Page, first, sentence: 1).CheckAsync();
        await NextBlock(tab.Page).ClickAsync();
        await Expect(tab.Page.Locator("[data-region][aria-busy]")).ToHaveCountAsync(1);

        await tab.Page.Clock.FastForwardAsync(SendingLimit);

        await Box(tab.Page, last, sentence: 2).CheckAsync();
        await RefreshAsync(tab.Page);
        await Expect(Rows(tab.Page)).ToContainTextAsync([$"item {first}, frase 1", $"item {last}, frase 2"]);
    }

    private static string NameOf(long item) => item.ToString(CultureInfo.InvariantCulture);

    private static ILocator NextBlock(IPage page) => page.GetByRole(AriaRole.Button, new() { Name = "Próximo bloco" });

    private static ILocator Box(IPage page, string item, int sentence) => page.Locator($"input[name={SupportList.Field}][value='{item}:{sentence}']");

    private static ILocator Label(IPage page, string item, int sentence) => page.Locator("label", new() { Has = Box(page, item, sentence) });

    private static ILocator Rows(IPage page) => page.Locator($"#{SupportList.RegionId} li");

    /// <summary>Marks the sentence with the space key and waits until the server keeps it.</summary>
    private static async Task MarkAsync(IPage page, string item, int sentence)
    {
        await Box(page, item, sentence).FocusAsync();
        var kept = await page.RunAndWaitForResponseAsync(() => page.Keyboard.PressAsync("Space"), response => response.Request.Method == "PUT");
        Assert.Equal(NoContent, kept.Status);
    }

    private static async Task RefreshAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "Atualizar a lista" }).FocusAsync();
        await page.Keyboard.PressAsync("Enter");
    }

    private async Task<(BrowserTab Tab, string Item)> OpenBlockAsync()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        return (await OpenBlockOfAsync(items), NameOf(items[0]));
    }

    private async Task<BrowserTab> OpenBlockOfAsync(IReadOnlyList<long> items)
    {
        var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync();
        await Expect(tab.Page.Locator(".sample__text").First).ToBeVisibleAsync();
        return tab;
    }
}
