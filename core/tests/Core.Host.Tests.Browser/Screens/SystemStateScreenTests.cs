using System.Diagnostics;
using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Host.Supervision;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Platform.Startup;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the state of the system (issue 604) in a real Chromium, over the host with the real gates and the real route: alive and fit apart, with each check of the startup and
/// its result (CA-1), the versions of the core, the service, the contract, the model and the schema (CA-2), and a person with neither the technical administration nor the audit
/// answered as for an address that does not exist (CA-3). A state is said in words, with a sign and a border of its own, and never by colour alone. The screen has no violation of WCAG
/// 2.1 A and AA in the light, in the dark, with less transparency and more contrast, and on the width of a phone, reads over the glass, and is reached by the keyboard alone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class SystemStateScreenTests(BrowserFixture browser, SystemHostFixture system) : IClassFixture<SystemHostFixture>
{
    private const string Route = "/estado-do-sistema";
    private const string Missing = "/zqx-nao-existe-6040";
    private const string ChecksRows = "[aria-labelledby=conferencias-titulo] tbody tr";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";
    private const string FocusedId = "() => document.activeElement === document.body ? 'body' : (document.activeElement.id || document.activeElement.className)";
    private const string FocusIsSeen =
        "() => { const s = getComputedStyle(document.activeElement); return document.activeElement.matches(':focus-visible') && s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0; }";
    private const string BorderOfFirst = "(tone) => { const s = getComputedStyle(document.querySelector('.mark--' + tone)); return s.borderTopStyle + ' ' + s.borderTopWidth; }";
    private const int PhoneWidth = 390;
    private const int PhoneHeight = 844;
    private const int StatusNotFound = 404;

    // Stands in for the process of the service, alive for as long as the screen is read; never let go of, since that would end the tests.
    private static readonly RunningService ThisProcess = new(Process.GetCurrentProcess(), port: 0);

    [Fact]
    public async Task TheSectionsWithoutABorderSetTheirPiecesAtTheIntervalOfAPanel()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);

        await SectionSpacing.AssertAtTheIntervalOfAPanelAsync(tab.Page);
    }

    [Fact]
    public async Task Ca1AliveAndFitAreSaidApartAndEachCheckOfTheStartupHasItsResult()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);

        await Expect(tab.Page.Locator("[aria-labelledby=agora-titulo]")).ToContainTextAsync("Vivo");
        await Expect(FactOf(tab.Page, "Vivo")).ToContainTextAsync("Sim: o sistema responde");
        await Expect(FactOf(tab.Page, "Apto")).ToContainTextAsync("Não: uma conferência feita ao iniciar falhou");
        await Expect(tab.Page.Locator(ChecksRows)).ToHaveCountAsync(2);
        await Expect(tab.Page.Locator(ChecksRows).Nth(0)).ToContainTextAsync(SystemCase.PassedCheck);
        await Expect(tab.Page.Locator(ChecksRows).Nth(0)).ToContainTextAsync("Passou");
        await Expect(tab.Page.Locator(ChecksRows).Nth(1)).ToContainTextAsync(SystemCase.FailedCheck);
        await Expect(tab.Page.Locator(ChecksRows).Nth(1)).ToContainTextAsync("Falhou");
        await Expect(FactOf(tab.Page, "Apto").GetByRole(AriaRole.Link, new() { Name = "Ver a conferência que falhou" })).ToHaveAttributeAsync("href", "#conferencia-que-falhou");
        await Expect(tab.Page.Locator(ChecksRows).Nth(1)).ToHaveAttributeAsync("aria-current", "true");
        await Expect(tab.Page.Locator(ChecksRows).Nth(1)).ToContainTextAsync($"{Sentence(SystemCase.FailedMessage)}. Encontrado: {SystemCase.FailedObserved}");
        await Expect(tab.Page.Locator("[aria-labelledby=conferencias-titulo]")).ToContainTextAsync("1 de 2 passaram");
    }

    [Fact]
    public async Task Ca1FitIsYesOnlyWhenEveryCheckPassed()
    {
        system.Case.Report = new StartupReport([CheckResult.Passed(SystemCase.PassedCheck, "a chave foi lida e confere", "arquivo de chaves do servidor")], DateTimeOffset.UtcNow);
        try
        {
            await using var tab = await OpenAsync(system.Host.Administrator);

            await Expect(FactOf(tab.Page, "Apto")).ToContainTextAsync("Sim: pronto para trabalhar");
            await Expect(tab.Page.Locator("[aria-labelledby=conferencias-titulo]")).ToContainTextAsync("1 de 1 passaram");
        }
        finally
        {
            system.Case.Report = new StartupReport(
                [
                    CheckResult.Passed(SystemCase.PassedCheck, "a chave foi lida e confere", "arquivo de chaves do servidor"),
                    CheckResult.Failed(SystemCase.FailedCheck, SystemCase.FailedMessage, "servidor de banco da instalação") with { Observed = SystemCase.FailedObserved },
                ],
                DateTimeOffset.UtcNow);
        }
    }

    [Fact]
    public async Task Ca2TheVersionsOfTheCoreTheContractTheServiceTheModelAndTheSchemaAreShownAndWhatIsNotObtainedIsSaidSo()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);

        await Expect(FactOf(tab.Page, "Núcleo")).ToContainTextAsync("9.8.7");
        await Expect(FactOf(tab.Page, "Núcleo")).ToContainTextAsync("0123456789abcdef0123456789abcdef01234567");
        await Expect(FactOf(tab.Page, "Esquema do banco")).ToContainTextAsync("0042");
        await Expect(FactOf(tab.Page, "Serviço de linguagem").Last).ToContainTextAsync("Não obtida");
        await Expect(FactOf(tab.Page, "Contrato do serviço")).ToContainTextAsync("Não obtida");
        await Expect(FactOf(tab.Page, "Modelo")).ToContainTextAsync("Não obtida");
    }

    [Fact]
    public async Task TheInstallationIsNamedInPortugueseWithTheMarkOfADemonstrationAndTheHeaderSaysItOnEveryPage()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);

        await Expect(FactOf(tab.Page, "Instalação")).ToHaveTextAsync("Gerador de bases conversacionais (demonstração)");
        await Expect(tab.Page.Locator(".header .header__demo")).ToContainTextAsync("Instalação de demonstração: não envie material real.");
        _ = await tab.Page.GotoAsync("/");
        await Expect(tab.Page.Locator(".header .header__demo")).ToHaveCountAsync(1);
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Auditor")]
    public async Task Ca3TheAdministrationAndTheAuditReachTheScreenAndItsEntryIsInTheMenu(string who)
    {
        var person = who == "Administrator" ? system.Host.Administrator : system.Host.Auditor;
        await using var tab = await OpenAsync(person);

        Assert.Equal(["Estado do sistema", "Configuração em vigor"], await tab.Page.Locator("nav .nav__link").AllInnerTextsAsync());
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Estado do sistema" })).ToHaveAttributeAsync("aria-current", "page");
    }

    [Theory]
    [InlineData(Route)]
    [InlineData("/configuracao")]
    public async Task Ca3WhoHasNeitherTheTechnicalAdministrationNorTheAuditIsAnsweredAsForAnAddressThatDoesNotExist(string route)
    {
        Assert.NotNull(route);
        await using var tab = await ScreenSession.SignedInAsync(browser, system.Host, system.Host.Annotator);

        var refused = await tab.Page.GotoAsync(route);
        var refusedPage = await tab.Page.ContentAsync();
        var missing = await tab.Page.GotoAsync(Missing);
        var missingPage = await tab.Page.ContentAsync();

        Assert.Equal((StatusNotFound, StatusNotFound), (refused?.Status, missing?.Status));
        Assert.Equal(missingPage.Replace(Missing, string.Empty, StringComparison.Ordinal), refusedPage.Replace(route, string.Empty, StringComparison.Ordinal));
        Assert.DoesNotContain("Estado do sistema", refusedPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Configuração em vigor", refusedPage, StringComparison.Ordinal);
        Assert.DoesNotContain(system.Case.Secret, refusedPage, StringComparison.Ordinal);
        Assert.Empty(await tab.Page.Locator("nav .nav__link").AllInnerTextsAsync());
    }

    [Fact]
    public async Task AStateIsSaidInWordsWithASignAndABorderOfItsOwnAndNeverByColourAlone()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);

        var borders = new[] { "good", "bad", "waiting" };
        var styles = new List<string>();
        foreach (var tone in borders)
        {
            styles.Add(await tab.Page.EvaluateAsync<string>(BorderOfFirst, tone));
        }

        Assert.Equal(borders.Length, styles.Distinct().Count());
        var marks = tab.Page.Locator(".mark");
        Assert.True(await marks.CountAsync() > 0);
        foreach (var mark in await marks.AllAsync())
        {
            Assert.NotEmpty((await mark.InnerTextAsync()).Replace("✓", string.Empty, StringComparison.Ordinal).Replace("✕", string.Empty, StringComparison.Ordinal).Trim());
            await Expect(mark.Locator(".mark__shape")).ToHaveAttributeAsync("aria-hidden", "true");
        }
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("ReducedTransparency")]
    [InlineData("HighContrast")]
    public async Task TheScreenHasNoViolationOfWcagAAndAaAndItsTextReadsOverTheGlass(string name)
    {
        var mode = MediaMode.Named(name);
        await using var tab = await OpenAsync(system.Host.Administrator);
        await mode.ApplyAsync(tab.Page);

        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, mode, "estado-do-sistema");
    }

    [Fact]
    public async Task TheScreenFitsThePhoneWidthWithoutScrollingSidewaysAndHasNoViolation()
    {
        await using var tab = await OpenAsync(system.Host.Administrator);
        await tab.Page.SetViewportSizeAsync(PhoneWidth, PhoneHeight);
        _ = await tab.Page.GotoAsync(Route);

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "celular", "estado-do-sistema");
    }

    [Fact]
    public async Task TheKeyboardAloneReachesTheHeaderTheMenuAndTheTableToScrollInOrderWithTheFocusSeen()
    {
        await using var tab = await OpenAsync(system.Host.Auditor);
        var reached = new List<string>();
        var seen = new List<bool>();

        for (var stop = 0; stop < HeaderStops.Count + 5; stop++)
        {
            await tab.Page.Keyboard.PressAsync("Tab");
            reached.Add(await tab.Page.EvaluateAsync<string>(FocusedId));
            seen.Add(await tab.Page.EvaluateAsync<bool>(FocusIsSeen));
        }

        Assert.Equal(HeaderStops.Then("nav__link", "nav__link", "facts__note", SystemStateScreen.RefreshId, HeaderStops.TableStop), reached);
        Assert.DoesNotContain(false, seen);
    }

    [Fact]
    public async Task RefreshingByTheKeyboardSaysTheAttemptInPlaceAndKeepsTheFocus()
    {
        await using var restarting = await SystemCase.StartAsync(TestContext.Current.CancellationToken, RecognizerKind.Http);
        restarting.Watch.Move(ServiceState.Unavailable);
        await using var tab = await OpenAsync(restarting.Host, restarting.Host.Administrator);
        await Expect(tab.Page).ToHaveTitleAsync(new Regex($"^{SystemStateScreen.Title}", RegexOptions.None, TimeSpan.FromSeconds(1)));
        var service = FactOf(tab.Page, "Serviço de linguagem").First;
        await Expect(service).ToContainTextAsync("Indisponível");
        _ = await tab.Page.EvaluateAsync("() => { window.zqxSamePage = true; }");
        for (var stop = 0; stop < HeaderStops.Count + 5 && await tab.Page.EvaluateAsync<string>(FocusedId) != SystemStateScreen.RefreshId; stop++)
        {
            await tab.Page.Keyboard.PressAsync("Tab");
        }

        restarting.Watch.Move(ServiceState.Restarting, 2);
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(service).ToContainTextAsync("Religando, tentativa 2 de 3");
        await Expect(tab.Page.Locator($"#{SystemStateScreen.LiveId}")).ToMatchAriaSnapshotAsync("- status: \"Serviço de linguagem: Religando, tentativa 2 de 3.\"");
        await Expect(tab.Page.Locator($"#{SystemStateScreen.RefreshId}")).ToBeFocusedAsync();
        Assert.True(await tab.Page.EvaluateAsync<bool>("() => window.zqxSamePage === true"), "The link loaded the page again.");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "estado-do-sistema-religando");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "estado-do-sistema-religando");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshingLeavesWhatHappenedAsThePersonLeftIt(bool unfolded)
    {
        await using var back = await SystemCase.StartAsync(TestContext.Current.CancellationToken, RecognizerKind.Http);
        back.Watch.Watch(ThisProcess, static _ => { });
        back.Watch.Tell(new LastRestart(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), 1));
        await using var tab = await OpenAsync(back.Host, back.Host.Administrator);
        var happened = tab.Page.Locator($"#{SystemStateScreen.NowId} details.more");
        if (unfolded)
        {
            await happened.Locator("summary").ClickAsync();
        }

        back.Watch.Tell(new LastRestart(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), 2));
        await tab.Page.Locator($"#{SystemStateScreen.RefreshId}").ClickAsync();

        await Expect(happened).ToContainTextAsync("na tentativa 2.");
        Assert.Equal(unfolded, await happened.EvaluateAsync<bool>("folded => folded.open"));
    }

    /// <summary>The message of a check as the page says it: with the first letter in capital.</summary>
    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>The detail of a term of the lists of facts, found by the term and not by the markup that holds it.</summary>
    private static ILocator FactOf(IPage page, string term) => page.Locator($"dl > div:has(dt:text-is('{term}')) dd");

    private Task<BrowserTab> OpenAsync(string name) => OpenAsync(system.Host, name);

    private async Task<BrowserTab> OpenAsync(ScreenHost host, string name)
    {
        var tab = await ScreenSession.SignedInAsync(browser, host, name);
        try
        {
            _ = await tab.Page.GotoAsync(Route);
            await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Estado do sistema", Level = 1 })).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
