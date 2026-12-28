using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The glossary in a real Chromium: the curation records an entry by the form, which is accessible in both modes, and who annotates consults and searches it by the keyboard in the place of
/// the text, beside the form, and comes back with the marks as they were.
/// </summary>
[Trait("Category", "Browser")]
public sealed class GlossaryScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string First = "#categoria-zqx-cat-a";
    private const string Principal = $"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]";

    [Fact]
    public async Task ConsultingTheGlossaryByTheKeyboardAndComingBackKeepsTheMarks()
    {
        await RecordAsync("zqx-termo-alfa");
        await RecordAsync("zqx-termo-beta");
        var items = await reversal.Case.ConversationAsync("zqx mensagem um");
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        var page = tab.Page;
        var open = page.GetByRole(AriaRole.Button, new() { Name = "Abrir o bloco" });
        await Expect(open).ToBeVisibleAsync();
        await CheckAsync(page, First);
        await CheckAsync(page, Principal);

        await page.Keyboard.PressAsync("g");

        var consulted = page.GetByRole(AriaRole.Region, new() { Name = "Glossário" });
        await Expect(consulted).ToContainTextAsync("zqx-termo-alfa");
        await Expect(consulted).ToContainTextAsync("zqx-termo-beta");
        await AssertMarkedAsync(page);
        await page.GetByLabel("Buscar termo ou texto").FillAsync("TERMO-BETA");
        await page.Keyboard.PressAsync("Enter");
        await Expect(consulted.GetByText("1 verbete com “TERMO-BETA”.")).ToBeVisibleAsync();
        await Expect(consulted).Not.ToContainTextAsync("zqx-termo-alfa");
        Assert.DoesNotContain("BETA", page.Url, StringComparison.OrdinalIgnoreCase);
        await AssertMarkedAsync(page);
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "anotacao-glossario");
        await page.GetByRole(AriaRole.Link, new() { Name = "Voltar ao texto" }).ClickAsync();

        await Expect(open).ToBeVisibleAsync();
        await Expect(consulted).ToHaveCountAsync(0);
        await AssertMarkedAsync(page);
    }

    [Fact]
    public async Task DoubtIsRecordedByKeyboardAndKeepsTheMarks()
    {
        var items = await reversal.Case.ConversationAsync("zqxalfa zqxbeta");
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        var page = tab.Page;
        await CheckAsync(page, First);
        await CheckAsync(page, Principal);
        await page.Keyboard.PressAsync("g");
        var open = page.GetByRole(AriaRole.Button, new() { Name = "Escolher a palavra" });
        await Expect(open).ToBeVisibleAsync();

        await open.FocusAsync();
        await page.Keyboard.PressAsync("Enter");

        var list = FieldOf(page, DoubtWords.WordField);
        await Expect(list).ToBeFocusedAsync();
        await AssertMarkedAsync(page);
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "anotacao-duvida");
        await page.Keyboard.TypeAsync("zqxb");
        await Expect(list).ToHaveValueAsync($"{items[0]}:1");
        await page.Keyboard.PressAsync("Tab");
        await Expect(page.Locator("#duvida-registrar")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByText(DoubtWords.Raised)).ToBeVisibleAsync();
        await Expect(list).ToHaveCountAsync(0);
        Assert.DoesNotContain("zqx", page.Url, StringComparison.Ordinal);
        await AssertMarkedAsync(page);
    }

    [Fact]
    public async Task EntryFormIsReachedFromTheTaxonomyByTheKeyboardAndPassesTheAccessibilityCheck()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Codebook);
        var link = tab.Page.GetByRole(AriaRole.Link, new() { Name = GlossaryEntryScreen.Title });
        for (var presses = 0; presses < 60 && !await link.EvaluateAsync<bool>("link => link === document.activeElement"); presses++)
        {
            await tab.Page.Keyboard.PressAsync("Tab");
        }

        await Expect(link).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");
        await Expect(FieldOf(tab.Page, GlossaryEntryScreen.TermField)).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "verbete-formulario");

        await FieldOf(tab.Page, GlossaryEntryScreen.TermField).FillAsync("zqx-termo-incompleto");
        await tab.Page.Locator("#registrar").ClickAsync();

        await Expect(FieldOf(tab.Page, GlossaryEntryScreen.MeaningField)).ToBeFocusedAsync();
        await Expect(FieldOf(tab.Page, GlossaryEntryScreen.TermField)).ToHaveValueAsync("zqx-termo-incompleto");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "verbete-recusado");
    }

    [Fact]
    public async Task RefusalKeepsWhatWasTypedAndFocusesTheField()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Glossary);
        var page = tab.Page;
        await FillAsync(page, "zqx-termo-conferido");
        var context = FieldOf(page, GlossaryEntryScreen.ContextField);
        await context.FillAsync(NamedPersonRecognizer.Name);

        await page.Locator("#registrar").ClickAsync();

        await Expect(page.GetByText("Parece ter nome de pessoa. Reescreva, ou confirme que não é.")).ToBeVisibleAsync();
        await Expect(context).ToBeFocusedAsync();
        await Expect(context).ToHaveValueAsync(NamedPersonRecognizer.Name);
        await Expect(FieldOf(page, GlossaryEntryScreen.TermField)).ToHaveValueAsync("zqx-termo-conferido");
        await Expect(FieldOf(page, GlossaryEntryScreen.ExampleField)).ToHaveValueAsync("zqx-exemplo");
        Assert.DoesNotContain(NamedPersonRecognizer.Name, page.Url, StringComparison.Ordinal);
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Light, "verbete-dado-pessoal");
        await ScreenAccessibility.AssertAccessibleAsync(page, MediaMode.Dark, "verbete-dado-pessoal");

        await page.GetByRole(AriaRole.Checkbox, new() { Name = "Conferi: não é dado pessoal" }).CheckAsync();
        await page.Locator("#registrar").ClickAsync();

        await Expect(page.GetByText(GlossaryEntryScreen.RecordedSaid)).ToBeVisibleAsync();
    }

    /// <summary>The curation is told by a live region how far the check went, and who annotates sees the entry only once it holds.</summary>
    [Fact]
    public async Task ProgressOfTheCheckIsReadByAScreenReader()
    {
        await RecordOnlyAsync("zqx-termo-conferindo");
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Codebook);
        var entry = tab.Page.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "zqx-termo-conferindo" });

        await Expect(entry.GetByRole(AriaRole.Status)).ToMatchAriaSnapshotAsync("- status: \"Em conferência: ainda não começou\"");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "glossario-em-conferencia");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "glossario-em-conferencia");

        await reversal.Case.LeaveCheckHalfwayAsync(1500, 12_400);
        _ = await tab.Page.ReloadAsync();

        await Expect(entry.GetByRole(AriaRole.Status)).ToMatchAriaSnapshotAsync("- status: \"Em conferência: 1.500 de 12.400 itens\"");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "glossario-conferencia-parcial");

        await reversal.Case.CheckGlossaryAsync();
        _ = await tab.Page.ReloadAsync();

        await Expect(entry.GetByText("Valendo")).ToBeVisibleAsync();
        await Expect(entry.GetByRole(AriaRole.Status)).ToHaveCountAsync(0);
    }

    // An entry is never erased, so a double click that recorded it twice would leave the copy there for good.
    [Fact]
    public async Task DoubleClickSendsTheEntryOnce()
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Glossary);
        var sent = 0;
        tab.Page.Request += (_, request) => sent += request.Method == "POST" ? 1 : 0;
        await FillAsync(tab.Page, "zqx-termo-duplo");

        await tab.Page.Locator("#registrar").DblClickAsync();

        await Expect(tab.Page.GetByText(GlossaryEntryScreen.RecordedSaid)).ToBeVisibleAsync();
        Assert.Equal(1, sent);
    }

    private static ILocator FieldOf(IPage page, string field) => page.Locator($"#{field}");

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

    private static async Task FillAsync(IPage page, string term)
    {
        await FieldOf(page, GlossaryEntryScreen.TermField).FillAsync(term);
        await FieldOf(page, GlossaryEntryScreen.MeaningField).FillAsync("zqx-sentido");
        await FieldOf(page, GlossaryEntryScreen.ContextField).FillAsync("zqx-contexto");
        await FieldOf(page, GlossaryEntryScreen.ExampleField).FillAsync("zqx-exemplo");
    }

    private async Task RecordAsync(string term)
    {
        await RecordOnlyAsync(term);
        await reversal.Case.CheckGlossaryAsync();
    }

    private async Task RecordOnlyAsync(string term)
    {
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.Glossary);
        await FillAsync(tab.Page, term);
        await tab.Page.Locator("#registrar").ClickAsync();
        await Expect(tab.Page.GetByText(GlossaryEntryScreen.RecordedSaid)).ToBeVisibleAsync();
    }
}
