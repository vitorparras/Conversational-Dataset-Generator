using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The assignment of a campaign in a real Chromium: what a person who left had not done is drawn again only after the page that says who receives it, the name behind a code waits for its own
/// button, and every screen of the way is accessible in both modes.
/// </summary>
[Trait("Category", "Browser")]
public sealed class AssignmentScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    [Fact]
    public async Task RedistributingAsksForConfirmation()
    {
        await using var tab = await LeftAsync("confirma");
        var page = tab.Page;

        await page.GetByRole(AriaRole.Link, new() { Name = "Repartir o que falta" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Repartir ");
        await Expect(page.GetByText("Por novo sorteio, com semente própria.")).ToBeVisibleAsync();
        await Expect(page.Locator("dt").First).ToContainTextAsync("Para ");
        Assert.Equal("0", await DrawsAsync());
        await page.GetByRole(AriaRole.Button, new() { Name = "Repartir", Exact = true }).ClickAsync();

        await Expect(page.Locator("#repartir")).ToHaveCountAsync(0);
        Assert.Equal(ScreenPaths.CampaignAssignment, new Uri(page.Url).AbsolutePath);
        Assert.Equal("1", await DrawsAsync());
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task EveryScreenOfTheAssignmentIsAccessible(string named)
    {
        var mode = MediaMode.Named(named);
        await using var tab = await LeftAsync(mode.Slug);
        var page = tab.Page;
        await AssertAccessibleAsync(page, mode, "atribuicao-saiu");
        await TargetSize.AssertTallEnoughAsync(page.GetByRole(AriaRole.Link, new() { Name = "Ver quem é" }).First);

        _ = await page.GotoAsync(ScreenPaths.CampaignRedistribution);
        await Expect(page.Locator("#repartir")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "atribuicao-repartir");
        await page.Locator("#repartir").ClickAsync();
        await Expect(page.Locator("#atribuicao-legenda")).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Link, new() { Name = "Ver quem é" }).First.ClickAsync();
        await Expect(page.Locator("#ver-nome")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "atribuicao-ver-quem-e");
        await page.Locator("#ver-nome").ClickAsync();
        await Expect(page.GetByText("Consulta registrada em")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "atribuicao-nome");
    }

    /// <summary>The assignment of a campaign of four items or more between the person who annotates and another of the test, who has just left with theirs.</summary>
    private async Task<BrowserTab> LeftAsync(string test)
    {
        var leaving = $"zqx-que-sai-{test}";
        for (var item = 0; item < 4; item++)
        {
            _ = await reversal.Case.ConversationAsync($"zqx mensagem {test} {item}");
        }

        await SeededCampaigns.CloseAsync(reversal.Host.Database.AppConnectionString, 1);
        await reversal.Host.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{leaving}', 'Anotação')");
        var person = long.Parse(await TextAsync($"SELECT id::text FROM public.person WHERE name = '{leaving}'"), System.Globalization.CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(reversal.Host.Database, person, ReversalCase.Domain, "Anotação");
        var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, ScreenPaths.CampaignNew);
        var page = tab.Page;
        await page.Locator($"input[name={CampaignTyped.FormField}]").First.CheckAsync();
        await page.GetByRole(AriaRole.Checkbox, new() { Name = reversal.Case.Annotator }).CheckAsync();
        await page.GetByRole(AriaRole.Checkbox, new() { Name = leaving }).CheckAsync();
        foreach (var (field, value) in new[] { (CampaignTyped.PairField, "0"), (CampaignTyped.FloorField, "0,70"), (CampaignTyped.RepeatField, "0"), (CampaignTyped.DaysField, "0") })
        {
            await page.Locator($"input[name={field}]").FillAsync(value);
        }

        foreach (var field in new[] { CampaignTyped.CountsField, CampaignTyped.SuggestionField, CampaignTyped.StopField })
        {
            await page.Locator($"input[name={field}]").First.CheckAsync();
        }

        await page.Locator("#conferir").ClickAsync();
        await page.Locator("#abrir").ClickAsync();
        await Expect(page.GetByText("Aberta em")).ToBeVisibleAsync();
        await SeededGrants.RevokeAsync(reversal.Host.Database, person, ReversalCase.Domain);
        await page.GetByRole(AriaRole.Link, new() { Name = "Ver atribuição" }).ClickAsync();
        await Expect(page.GetByText("não anota mais neste domínio")).ToBeVisibleAsync();
        return tab;
    }

    /// <summary>How many times the campaign open was drawn again.</summary>
    private Task<string> DrawsAsync() => TextAsync(
        "SELECT count(*)::text FROM public.custody_event WHERE step = 'campaign_redistributed' AND item_id = (SELECT max(item_id) FROM public.custody_event WHERE step = 'campaign_opened')");

    private async Task<string> TextAsync(string query) => Assert.Single(await reversal.Host.Database.FirstColumnAsOwnerAsync(query));

    private static async Task AssertAccessibleAsync(IPage page, MediaMode mode, string capture)
    {
        await ScreenAccessibility.AssertAccessibleAsync(page, mode, capture);
        await ModeCapture.SaveAsync(page, $"{mode.Slug}-celular", capture);
    }
}
