using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The decisions of criterion in a real Chromium: the curation records one by the form, which is accessible in both modes, and who annotates consults them by the key in the place of the
/// text, beside the form, and comes back with the marks as they were.
/// </summary>
[Trait("Category", "Browser")]
public sealed class CriteriaScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string First = "#categoria-zqx-cat-a";
    private const string Principal = $"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]";

    [Fact]
    public async Task ConsultingCriteriaAndComingBackKeepsTheMarks()
    {
        await RecordAsync("zqx-pergunta-consulta");
        var items = await reversal.Case.ConversationAsync("zqx mensagem um");
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        var page = tab.Page;
        var open = page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" });
        await open.ClickAsync();
        await Expect(page.GetByText("zqx mensagem um")).ToBeVisibleAsync();
        await CheckAsync(page, First);
        await CheckAsync(page, Principal);

        await page.Keyboard.PressAsync("c");

        var consulted = page.GetByRole(AriaRole.Region, new() { Name = "Decisões de critério" });
        await Expect(consulted).ToContainTextAsync("zqx-pergunta-consulta");
        await Expect(page.GetByText("zqx mensagem um")).ToHaveCountAsync(0);
        await AssertMarkedAsync(page);
        await page.GetByLabel("Mostrar substituídas").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Mostrar", Exact = true }).ClickAsync();
        await Expect(page.GetByLabel("Mostrar substituídas")).ToBeCheckedAsync();
        await AssertMarkedAsync(page);
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "anotacao-criterios");
        await page.GetByRole(AriaRole.Link, new() { Name = "Voltar ao texto" }).ClickAsync();

        await Expect(open).ToBeVisibleAsync();
        await Expect(consulted).ToHaveCountAsync(0);
        await AssertMarkedAsync(page);
        _ = await page.ReloadAsync();
        await AssertMarkedAsync(page);
    }

    [Fact]
    public async Task CriterionFormPassesTheAccessibilityCheck()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Criteria);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "criterio-formulario");

        await tab.Page.GetByLabel("Pergunta").FillAsync("zqx-pergunta-incompleta");
        await tab.Page.Locator("#registrar").ClickAsync();

        await Expect(tab.Page.Locator($"#{CriterionScreen.DecisionField}")).ToBeFocusedAsync();
        await Expect(tab.Page.GetByLabel("Pergunta")).ToHaveValueAsync("zqx-pergunta-incompleta");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "criterio-recusado");
    }

    // A decision is never erased, so a double click that recorded it twice would leave the copy there for good.
    [Fact]
    public async Task DoubleClickSendsTheCriterionOnce()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Criteria);
        var sent = 0;
        tab.Page.Request += (_, request) => sent += request.Method == "POST" ? 1 : 0;
        await FillAsync(tab.Page, "zqx-pergunta-dupla");

        await tab.Page.Locator("#registrar").DblClickAsync();

        await Expect(tab.Page.GetByText("Decisão registrada")).ToBeVisibleAsync();
        Assert.Equal(1, sent);
    }

    private static async Task AssertMarkedAsync(IPage page)
    {
        await Expect(page.Locator(First)).ToBeCheckedAsync();
        await Expect(page.Locator(Principal)).ToBeCheckedAsync();
    }

    private static async Task CheckAsync(IPage page, string field)
    {
        var kept = await page.RunAndWaitForResponseAsync(() => page.Locator(field).CheckAsync(), response => response.Request.Method == "PUT");
        Assert.Equal(204, kept.Status);
    }

    private static async Task FillAsync(IPage page, string question)
    {
        await page.GetByLabel("Pergunta").FillAsync(question);
        await page.Locator($"#{CriterionScreen.DecisionField}").FillAsync("zqx-decisao");
        await page.Locator($"#{CriterionScreen.ReasonField}").FillAsync("zqx-razao");
    }

    private async Task RecordAsync(string question)
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Criteria);
        await FillAsync(tab.Page, question);
        await tab.Page.Locator("#registrar").ClickAsync();
        await Expect(tab.Page.GetByText("Decisão registrada")).ToBeVisibleAsync();
    }
}
