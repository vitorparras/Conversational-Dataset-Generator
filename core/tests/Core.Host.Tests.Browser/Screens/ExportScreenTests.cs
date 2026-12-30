using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Host.Tests.Releasing;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screens of the request to export in a real Chromium: asked for without the mouse, each error tied to its field, and every state with no violation of WCAG 2.2 A and AA on the width of a phone
/// and of a desk, with nothing scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ExportScreenTests(BrowserFixture browser, ExportHostFixture fixture) : IClassFixture<ExportHostFixture>
{
    private const int MostStops = 80;
    private const int FollowingTurn = 5000;
    private const int MostAsked = 60;
    private const int MostTries = 5000;
    private const int SpareTurns = 50;
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";
    private const string Stop = "() => document.activeElement.id || document.activeElement.name || ''";

    public static TheoryData<string, int, int, string> EveryStateAtBothSizes()
    {
        var data = new TheoryData<string, int, int, string>();
        foreach (var slug in ExportPieceCase.Slugs)
        {
            data.Add(slug, 390, 844, "celular");
            data.Add(slug, 1366, 768, "1366");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryStateAtBothSizes))]
    public async Task EveryStatePassesTheAccessibilityCheckAtBothSizes(string slug, int width, int height, string size)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(ExportPieceCase.AddressOf(slug));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, size, $"exportacao-{slug}");
    }

    [Fact]
    public async Task RequestIsSentByTheKeyboardAloneAndTheErrorIsTiedToItsField()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        _ = await page.GotoAsync(ScreenPaths.ReleaseNew);

        await ReachAsync(page, ReleaseAsked.ContractField);
        await page.Keyboard.TypeAsync(ReleaseCase.Contract);
        await page.Keyboard.PressAsync("Enter");

        var recipient = page.Locator($"#{ReleaseAsked.RecipientField}");
        await Expect(recipient).ToBeFocusedAsync();
        await Expect(recipient).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(recipient).ToHaveAttributeAsync("aria-describedby", new Regex($"{ReleaseAsked.RecipientField}-erro", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(page.Locator($"#{ReleaseAsked.RecipientField}-erro")).ToHaveTextAsync("Informe quem recebe.");
        await Expect(page.Locator($"#{ReleaseAsked.ContractField}")).ToHaveValueAsync(ReleaseCase.Contract);

        await page.Keyboard.TypeAsync(ReleaseCase.Recipient);
        await ReachAsync(page, "enviar");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = ReleaseListScreen.Title })).ToBeVisibleAsync();
        await Expect(page.GetByText("Falta outra pessoa da Curadoria aprovar.")).ToBeVisibleAsync();
        Assert.DoesNotContain(ReleaseCase.Recipient, page.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(ReleaseCase.Recipient, await page.ContentAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequestIsApprovedThroughTheConfirmationByTheKeyboardAlone()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        _ = await page.GotoAsync(ScreenPaths.Releases);

        await page.Locator("[aria-labelledby='decidir-legenda'] a").First.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Aprovar o pedido 12" })).ToBeVisibleAsync();
        await ReachAsync(page, "aprovar");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Aprovar esta exportação?" })).ToBeVisibleAsync();
        await ReachAsync(page, "confirmar");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByText("a aprovação foi gravada")).ToBeVisibleAsync();
        await Expect(page.GetByText("Aprovado até 27/12/2026")).ToBeVisibleAsync();
        await Expect(page.Locator("#aprovar")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task FileIsTakenByTheKeyboardAndThePageSaysToReloadForItsMark()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("entrega"));
        await ReachAsync(page, "retirar");

        var taken = await page.RunAndWaitForDownloadAsync(() => page.Keyboard.PressAsync("Enter"));

        Assert.Equal("exportacao-12.zip", taken.SuggestedFilename);
        await Expect(page.GetByText("Quando o download terminar, recarregue a página para ver a marca.")).ToBeVisibleAsync();
        Assert.EndsWith(ExportPieceCase.AddressOf("entrega"), page.Url, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("entrega", "#retirar")]
    [InlineData("produzir", "#produzir")]
    public async Task WayBackToTheRequestStandsBesideTheMainButton(string slug, string main)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        await tab.Page.SetViewportSizeAsync(1366, 768);
        _ = await tab.Page.GotoAsync(ExportPieceCase.AddressOf(slug));
        await Expect(tab.Page.Locator("#pedido")).ToBeVisibleAsync();

        var button = await tab.Page.Locator(main).BoundingBoxAsync();
        var back = await tab.Page.Locator("#pedido").BoundingBoxAsync();

        Assert.Equal(button!.Y, back!.Y, 0.5f);
    }

    [Fact]
    public async Task CopyFoundOutsideIsTracedByItsMarkByTheKeyboardAlone()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        _ = await page.GotoAsync(ScreenPaths.Releases);
        await Expect(page.Locator("#pedidos-marca")).ToBeHiddenAsync();

        await page.Locator("#filtro summary").FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await ReachAsync(page, "pedidos-marca");
        await page.Keyboard.TypeAsync(ReleaseCase.Mark);
        await ReachAsync(page, "filtrar");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#pedidos-marca")).ToHaveValueAsync(ReleaseCase.Mark);
        await Expect(page.Locator("[aria-labelledby='pedidos-legenda'] tbody tr")).ToHaveCountAsync(1);
        await Expect(page.Locator("[aria-labelledby='pedidos-legenda'] tbody tr")).ToContainTextAsync("Entregue em 21/12/2026");
    }

    [Fact]
    public async Task ProductionIsFollowedInPlaceWithoutTakingTheFocus()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        var said = page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Conferindo: Parecer, 4 de 11." });
        await Expect(said).ToBeVisibleAsync();
        await page.Locator("#pedido").FocusAsync();
        _ = await page.EvaluateAsync("() => { document.getElementById('producao-andamento').zqx = true; }");
        var finished = new Uri(new Uri(page.Url), ExportPieceCase.AddressOf("produzida")).ToString();
        await page.RouteAsync("**" + ExportPieceCase.AddressOf("produzindo"), route => route.ContinueAsync(new() { Url = finished }));
        var asked = CountAsked(page);

        await TurnsAsync(page, MostTries, () => asked() > 0);

        await Expect(page.Locator("#producao-andamento")).ToHaveTextAsync("Todas as conferências passaram.");
        Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('producao-andamento').zqx === true"));
        await Expect(page.Locator("#pedido")).ToBeFocusedAsync();
        await Expect(page.Locator("[data-follow]")).ToHaveCountAsync(0);
        Assert.EndsWith(ExportPieceCase.AddressOf("produzindo"), page.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageThatIsNotSeenDoesNotAskForItselfUntilItIsSeenAgain()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        var asked = CountAsked(page);
        _ = await page.EvaluateAsync("() => { window.zqx = true; Object.defineProperty(document, 'hidden', { get: () => window.zqx }); }");
        await TurnsAsync(page, SpareTurns);
        var whileHidden = asked();

        _ = await page.EvaluateAsync("() => { window.zqx = false; }");
        await TurnsAsync(page, MostTries, () => asked() > 0);

        Assert.Equal((0, true), (whileHidden, asked() > 0));
    }

    [Fact]
    public async Task PageLeftOpenStopsAskingForItself()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        var asked = CountAsked(page);

        await TurnsAsync(page, MostTries, () => asked() >= MostAsked);
        await TurnsAsync(page, SpareTurns);

        Assert.Equal(MostAsked, asked());
        await Expect(page.Locator("[data-follow]")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task SessionThatEndedLeadsToTheEntryAndNotIntoTheRegion()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        await page.Context.ClearCookiesAsync();

        await TurnsAsync(page, MostTries, () => page.Url.Contains("/entrada", StringComparison.Ordinal));

        await page.WaitForURLAsync("**/entrada*");
        await Expect(page.Locator("#entrada-nome")).ToBeVisibleAsync();
        await Expect(page.Locator("#producao")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task FailureOfTheServerLeavesThePageAsItIsAndTheNextTurnAsksAgain()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        _ = await page.EvaluateAsync("() => { window.zqx = true; }");
        await page.RouteAsync("**" + ExportPieceCase.AddressOf("produzindo"), route => route.FulfillAsync(new() { Status = 503, ContentType = "text/html", Body = "<p>zqx</p>" }));
        var asked = CountAsked(page);

        await TurnsAsync(page, MostTries, () => asked() > 1);

        Assert.True(asked() > 1);
        Assert.True(await page.EvaluateAsync<bool>("() => window.zqx === true"));
        await Expect(page.Locator("#producao")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task CheckThatStoppedTheProductionIsReadInTheRowAndInTheNotice()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;

        _ = await page.GotoAsync(ExportPieceCase.AddressOf("parou-dado-pessoal"));

        await Expect(page.GetByRole(AriaRole.Row, new() { Name = "Dado pessoal" })).ToContainTextAsync("Não passou");
        await Expect(page.GetByText("há o que parece dado pessoal no que sairia.")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Item 1240" })).ToBeVisibleAsync();
        await Expect(page.Locator("a[download]")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("aprovado-impedido", "se o conjunto continuar o mesmo, a aprovação volta a valer até 27/12/2026")]
    [InlineData("aprovado-sem-saida", "a aprovação não volta a valer")]
    [InlineData("aprovado-nao-medido", "fale com a Administração técnica")]
    [InlineData("parou-selo-reinicio", "Peça à Administração técnica que confira o selo.")]
    [InlineData("parou-aprovacao-reinicio", "veja no pedido o que fazer")]
    [InlineData("parou-dado-pessoal-reinicio", "veja no pedido o que fazer")]
    public async Task WhatToDoAboutAnApprovalThatIsStoppedIsAnnouncedOnce(string slug, string told)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);

        _ = await tab.Page.GotoAsync(ExportPieceCase.AddressOf(slug));

        await Expect(tab.Page.GetByRole(AriaRole.Alert)).ToHaveCountAsync(1);
        await Expect(tab.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync(told);
    }

    [Fact]
    public async Task ListLeadsByTheKeyboardToWhereEachReasonIsMended()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        _ = await tab.Page.GotoAsync(ScreenPaths.Releases);
        var row = tab.Page.GetByRole(AriaRole.Row, new() { Name = "Exportação 14" });
        await row.GetByRole(AriaRole.Link, new() { Name = "Exportação 14", Exact = true }).FocusAsync();

        foreach (var (name, where) in new[] { (ReportsScreen.Title, ScreenPaths.Reports), (RerunScreen.Title, ScreenPaths.Rerun), (OpinionScreen.Title, ScreenPaths.Opinion) })
        {
            await tab.Page.Keyboard.PressAsync("Tab");
            var link = row.GetByRole(AriaRole.Link, new() { Name = name, Exact = true });
            await Expect(link).ToBeFocusedAsync();
            await Expect(link).ToHaveAttributeAsync("href", where);
        }
    }

    /// <summary>Counts the times the page asked for itself and was answered.</summary>
    private static Func<int> CountAsked(IPage page)
    {
        var asked = 0;
        page.RequestFinished += (_, request) => asked += request.ResourceType == "fetch" ? 1 : 0;
        return () => Volatile.Read(ref asked);
    }

    /// <summary>Moves the clock of the page one turn at a time, since the next turn is only set after the answer of the one before.</summary>
    private static async Task TurnsAsync(IPage page, int most, Func<bool>? isEnough = null)
    {
        for (var turn = 0; turn < most && isEnough?.Invoke() != true; turn++)
        {
            await page.Clock.RunForAsync(FollowingTurn);
        }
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
}
