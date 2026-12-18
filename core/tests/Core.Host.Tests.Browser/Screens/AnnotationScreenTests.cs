using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen that reads an item to annotate (issue 126) in a real Chromium, over the host with the real gates, the real route and the desk the root registers: the block says where it
/// stands in its title, the address opens no text, the block and its neighbour are posted and swapped into the region of the text, which keeps the form beside it as it was, a reload
/// opens nothing, and the page has no violation of WCAG 2.1 A and AA, in the light and in the dark, on 1280 px and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class AnnotationScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    // Nine messages: three blocks of four, the last with one.
    private static readonly string[] Messages = [.. Enumerable.Range(0, 9).Select(at => string.Create(CultureInfo.InvariantCulture, $"zqx mensagem {at}"))];

    [Fact]
    public async Task BlockSaysItsPositionAndReachesTheNeighbour()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 1 de 3", Level = 2 })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 3")).ToHaveCountAsync(0);

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync();

        await Expect(tab.Page.GetByText("zqx mensagem 3")).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 4")).ToHaveCountAsync(0);

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Próximo bloco" }).ClickAsync();

        var second = tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 2 de 3", Level = 2 });
        await Expect(second).ToBeFocusedAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 4")).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 3")).ToHaveCountAsync(0);
        await Expect(tab.Page).ToHaveURLAsync(new Regex($"{ScreenPaths.MarkingItemOf(items[0])}$", RegexOptions.None, TimeSpan.FromSeconds(1)));

        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 1 de 3", Level = 2 })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 0")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task SwapKeepsWhatWasMarkedOutsideTheRegion()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        _ = await tab.Page.EvaluateAsync($"() => {{ document.getElementById('{MarkingForm.Id}').dataset.mark = 'zqx-marcado'; window.zqxMark = 'same page'; }}");

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Próximo bloco" }).ClickAsync();

        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 2 de 3", Level = 2 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator($"#{MarkingForm.Id}")).ToHaveAttributeAsync("data-mark", "zqx-marcado");
        Assert.Equal("same page", await tab.Page.EvaluateAsync<string>("() => window.zqxMark"));
    }

    [Fact]
    public async Task ScopeChangesItsWordsInTheSamePlaceWhenABlockIsSwappedIn()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        var scope = tab.Page.Locator($"#{ScopeNote.Id}");
        await Expect(scope).ToContainTextAsync("0 de 9 itens lidos");
        _ = await scope.EvaluateAsync("said => { said.dataset.mark = 'zqx-marcado'; }");

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync();

        await Expect(scope).ToContainTextAsync("4 de 9 itens lidos");
        await Expect(scope).ToHaveAttributeAsync("data-mark", "zqx-marcado");
    }

    [Fact]
    public async Task MenuClosedOnAPhoneStaysClosedWhenTheAnswerTakesTheWholePage()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        await tab.Page.SetViewportSizeAsync(EmptyingPages.PhoneWidth, EmptyingPages.PhoneHeight);
        _ = await tab.Page.EvaluateAsync("() => { location.hash = 'cabecalho-menu'; }");
        _ = await tab.Page.ReloadAsync();
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "true");
        await tab.Page.Locator("#cabecalho-abrir").ClickAsync();
        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeHiddenAsync();
        var account = await tab.Page.Context.NewPageAsync();
        _ = await account.GotoAsync(ScreenPaths.Account);
        await Expect(account.GetByRole(AriaRole.Heading, new() { Name = AccountScreen.Title, Level = 1 })).ToBeVisibleAsync();
        var page = await account.ContentAsync();
        await account.CloseAsync();
        await tab.Page.RouteAsync($"**{ScreenPaths.MarkingItemOf(items[0])}", route => route.FulfillAsync(new() { ContentType = "text/html; charset=utf-8", Body = page }));

        _ = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync(), $"**{ScreenPaths.MarkingItemOf(items[0])}");

        await Expect(tab.Page.Locator("h1")).ToHaveTextAsync(AccountScreen.Title);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = AccountScreen.Title, Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.Locator("#cabecalho-abrir")).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(tab.Page.Locator("#cabecalho-menu")).ToBeHiddenAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BlockOpenedAfterTheWayBackOfTheBrowserCountsInTheScopeRecorded(bool forthAgain)
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        var criteria = tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Decisões de critério" });
        var block = tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 1 de 3", Level = 2 });
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 3")).ToBeVisibleAsync();
        await tab.Page.Locator("#criterios").ClickAsync();
        await Expect(criteria).ToBeVisibleAsync();
        _ = await tab.Page.GoBackAsync();
        await Expect(block).ToBeVisibleAsync();
        if (forthAgain)
        {
            _ = await tab.Page.GoForwardAsync();
            await Expect(criteria).ToBeVisibleAsync();
            await tab.Page.GetByRole(AriaRole.Link, new() { Name = "Voltar ao texto" }).ClickAsync();
            await Expect(block).ToBeVisibleAsync();
        }

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Próximo bloco" }).ClickAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 4")).ToBeVisibleAsync();
        await tab.Page.Locator($"#{MarkingForm.UndecidedField}").CheckAsync();
        await tab.Page.GetByRole(AriaRole.Radiogroup, new() { Name = "Motivo" }).GetByRole(AriaRole.Radio).First.CheckAsync();
        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.GetByText(MarkingScreen.RecordedNow)).ToBeVisibleAsync();
        Assert.Equal(8, await ItemsReadAsync(items[0]));
    }

    [Fact]
    public async Task ReadingPassesTheAccessibilityCheckAtBothSizes()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[5]));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 2 de 3", Level = 2 })).ToBeVisibleAsync();
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" }).ClickAsync();
        await Expect(tab.Page.GetByText("zqx mensagem 5")).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-bloco");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-bloco");

        await tab.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar no material" }).FillAsync("mensagem 6");
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Buscar" }).ClickAsync();

        await Expect(tab.Page.Locator("mark")).ToHaveTextAsync("mensagem 6");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-busca");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-busca");
    }

    /// <summary>How many items the scope of the annotation recorded on the item says were read.</summary>
    private async Task<int> ItemsReadAsync(long item)
    {
        await using var source = NpgsqlDataSource.Create(reversal.Host.Database.SuperuserConnectionString);
        await using var command = source.CreateCommand("SELECT scope_items_read FROM content.annotation WHERE item_id = @item");
        _ = command.Parameters.AddWithValue("item", item);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
