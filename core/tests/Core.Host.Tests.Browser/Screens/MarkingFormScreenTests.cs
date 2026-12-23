using System.Collections.Concurrent;
using System.Globalization;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using Npgsql;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The form of the annotation in a real Chromium, over the host with the real gates and the real route: the key of a category checks its box at once outside a field of text
/// and only types inside one, the principal is chosen with the arrows, the button that records is in sight without scrolling, a refusal takes the focus to the group it is about, who does not decide gives a reason in place of the label, and the form passes the accessibility check on both sizes.
/// </summary>
[Trait("Category", "Browser")]
public sealed class MarkingFormScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string First = "#categoria-zqx-cat-a";

    private const string Second = "#categoria-zqx-cat-a1";

    /// <summary>What has the focus, and whether the bar that records is drawn over any of it; nothing when the focus is in the bar or out of the text and the form.</summary>
    private const string FocusInSight = """
        () => {
          const focused = document.activeElement;
          const bar = document.querySelector('.anotar__acoes');
          if (!bar.closest('.anotar').contains(focused) || bar.contains(focused)) { return null; }
          const box = (focused.closest('label') ?? focused).getBoundingClientRect();
          const inSight = box.top >= 0 && box.bottom <= bar.getBoundingClientRect().top;
          return `${inSight ? 'in sight' : 'covered'}: ${focused.name ?? focused.tagName} ${focused.value ?? ''}`;
        }
        """;

    private static readonly string[] Messages = ["zqx mensagem um", "zqx mensagem dois", "zqx mensagem tres", "zqx mensagem quatro"];

    [Fact]
    public async Task CategoryKeyChecksTheBoxOutsideATextField()
    {
        await using var tab = await OpenAsync();
        await Expect(tab.Page.Locator(First)).Not.ToBeCheckedAsync();

        await tab.Page.Keyboard.PressAsync("1");
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await tab.Page.Keyboard.PressAsync("2");

        await Expect(tab.Page.Locator(Second)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator("input[name=categoria]:checked")).ToHaveCountAsync(2);

        await tab.Page.Keyboard.PressAsync("1");

        await Expect(tab.Page.Locator(First)).Not.ToBeCheckedAsync();
    }

    [Fact]
    public async Task SameKeyInTheSearchChecksNothing()
    {
        await using var tab = await OpenAsync();
        var search = tab.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar no material" });

        await search.PressSequentiallyAsync("12e");

        await Expect(search).ToHaveValueAsync("12e");
        await Expect(tab.Page.Locator($"#{MarkingForm.Id} input:checked:not([name={MarkingForm.LevelField}])")).ToHaveCountAsync(0);
        await Expect(Levels(tab.Page).First).ToBeCheckedAsync();
    }

    [Fact]
    public async Task PrincipalIsChosenWithArrows()
    {
        await using var tab = await OpenAsync();
        var principal = tab.Page.GetByRole(AriaRole.Radiogroup, new() { Name = "Principal" });

        await principal.GetByRole(AriaRole.Radio).First.FocusAsync();
        await tab.Page.Keyboard.PressAsync("Space");
        await Expect(principal.Locator("input[value=zqx-cat-a]")).ToBeCheckedAsync();
        await tab.Page.Keyboard.PressAsync("ArrowDown");

        await Expect(principal.Locator("input[value=zqx-cat-a1]")).ToBeCheckedAsync();
        await Expect(principal.Locator("input[value=zqx-cat-a1]")).ToBeFocusedAsync();

        await tab.Page.Keyboard.PressAsync(MarkingForm.TieKey);

        await Expect(principal.Locator($"input[value={MarkingForm.Tie}]")).ToBeCheckedAsync();
        await Expect(principal.Locator("input:checked")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task LevelIsChosenByKeyboard()
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator("#anotacao-titulo").FocusAsync();

        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(Levels(tab.Page).First).ToBeFocusedAsync();
        await Expect(Levels(tab.Page).First).ToBeCheckedAsync();
        await tab.Page.Keyboard.PressAsync("ArrowDown");

        await Expect(Levels(tab.Page).Last).ToBeFocusedAsync();
        await Expect(Levels(tab.Page).Last).ToBeCheckedAsync();
        await Expect(Levels(tab.Page)).ToHaveCountAsync(2);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-material-inteiro");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-material-inteiro");
    }

    [Theory]
    [InlineData(1366, 768, "1366")]
    [InlineData(EmptyingPages.PhoneWidth, EmptyingPages.PhoneHeight, "celular")]
    public async Task RecordIsVisibleWithoutScrolling(int width, int height, string size)
    {
        await using var tab = await OpenAsync();
        await tab.Page.SetViewportSizeAsync(width, height);

        await Expect(tab.Page.Locator("#gravar")).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.Equal(0, await tab.Page.EvaluateAsync<int>("() => Math.round(window.scrollY)"));
        await ModeCapture.SaveAsync(tab.Page, size, "anotacao-formulario");
    }

    [Fact]
    public async Task FormPassesTheAccessibilityCheckAtBothSizes()
    {
        await using var tab = await OpenAsync();
        await Expect(tab.Page.GetByText(MarkingForm.Suggested)).ToHaveCountAsync(1);
        await tab.Page.Locator(First).CheckAsync();
        await tab.Page.Locator($"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]").CheckAsync();

        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-formulario");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-formulario");
    }

    [Fact]
    public async Task RefusalTakesTheFocusToThePrincipalAndKeepsWhatWasMarked()
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator(First).CheckAsync();

        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.GetByText("Escolha a principal, ou o empate entre as marcadas.")).ToBeVisibleAsync();
        await Expect(tab.Page.Locator($"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]")).ToBeFocusedAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-formulario-recusado");
    }

    [Fact]
    public async Task ReasonsTakeThePlaceOfTheLabelWhileTheOptionIsMarked()
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator(First).CheckAsync();
        await Expect(Reasons(tab.Page)).ToHaveCountAsync(0);

        await Option(tab.Page).CheckAsync();

        await Expect(Reasons(tab.Page)).ToHaveCountAsync(2);
        await Expect(tab.Page.Locator(First)).ToBeHiddenAsync();
        await Expect(tab.Page.Locator($"#{MarkingForm.DimensionsId}")).ToBeHiddenAsync();
        await tab.Page.Keyboard.PressAsync("2");
        await tab.Page.Keyboard.PressAsync(MarkingForm.TieKey);

        await Option(tab.Page).UncheckAsync();

        await Expect(Reasons(tab.Page)).ToHaveCountAsync(0);
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).Not.ToBeCheckedAsync();
        await Expect(tab.Page.Locator($"input[name={MarkingForm.PrincipalField}]:checked")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task NotDecidingIsRecordedWithTheKeyboardAlone()
    {
        await using var tab = await OpenAsync();
        await tab.Page.Locator("#anotacao-titulo").FocusAsync();

        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(Levels(tab.Page).First).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(Option(tab.Page)).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Space");
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(Reasons(tab.Page).First).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Reasons(tab.Page).Last).ToBeCheckedAsync();
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.Locator("#gravar")).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task MissingReasonTakesTheFocusAndPassesTheAccessibilityCheckAtBothSizes()
    {
        await using var tab = await OpenAsync();
        await Option(tab.Page).CheckAsync();

        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.GetByText("Escolha um motivo da lista.")).ToBeVisibleAsync();
        await Expect(Option(tab.Page)).ToBeCheckedAsync();
        await Expect(Reasons(tab.Page).First).ToBeFocusedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-sem-motivo");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-sem-motivo");
    }

    // Below 30rem of height, as on a phone on its side or with the keyboard open, the bar stays in the form instead of at the foot of the window.
    [Theory]
    [InlineData(EmptyingPages.PhoneWidth, EmptyingPages.PhoneHeight)]
    [InlineData(EmptyingPages.PhoneWidth, 440)]
    [InlineData(320, EmptyingPages.PhoneHeight)]
    public async Task BarNeverCoversWhatHasTheFocusOnThePhone(int width, int height)
    {
        await using var tab = await OpenAsync();
        await tab.Page.SetViewportSizeAsync(width, height);
        await tab.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar no material" }).FocusAsync();

        var reached = await FocusedAsync(tab.Page, "Tab");
        await tab.Page.Locator("#gravar").FocusAsync();
        await tab.Page.Keyboard.PressAsync("Shift+Tab");
        reached.AddRange(await FocusedAsync(tab.Page, "Shift+Tab"));

        Assert.Contains(reached, focused => focused.Contains(MarkingForm.PrincipalField, StringComparison.Ordinal));
        Assert.DoesNotContain(reached, focused => focused.StartsWith("covered", StringComparison.Ordinal));

        await tab.Page.Locator(First).CheckAsync();
        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.Locator($"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]")).ToBeFocusedAsync();
        Assert.StartsWith("in sight", await tab.Page.EvaluateAsync<string?>(FocusInSight), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(EmptyingPages.PhoneWidth)]
    [InlineData(320)]
    public async Task BarOfTheActionsTakesTwoLinesOnThePhone(int width)
    {
        await using var tab = await OpenAsync();
        await tab.Page.SetViewportSizeAsync(width, EmptyingPages.PhoneHeight);

        var lines = await tab.Page.Locator(".anotar__acoes .button").EvaluateAllAsync<double[]>("found => [...new Set(found.map(one => one.getBoundingClientRect().top))]");

        Assert.Equal(2, lines.Length);
        var heights = await tab.Page.Locator(".anotar__acoes .button").EvaluateAllAsync<double[]>("found => found.map(one => one.getBoundingClientRect().height)");
        Assert.All(heights, height => Assert.True(height >= 44, $"A button is {height} px tall."));
        Assert.Equal(0, await tab.Page.EvaluateAsync<int>(EmptyingPages.Overflow));
    }

    [Theory]
    [InlineData(1366)]
    [InlineData(EmptyingPages.PhoneWidth)]
    public async Task ItemToAnnotateHasABackgroundOfItsOwn(int width)
    {
        await using var tab = await OpenAsync();
        await tab.Page.SetViewportSizeAsync(width, EmptyingPages.PhoneHeight);

        var painted = await tab.Page.Locator(".paged-list > li").EvaluateAllAsync<bool[]>("found => found.map(one => getComputedStyle(one).backgroundColor !== 'rgba(0, 0, 0, 0)')");

        Assert.Single(painted, own => own);
    }

    [Fact]
    public async Task MarksSurviveOpeningAnotherRegionAndReloading()
    {
        await using var tab = await OpenAsync();
        var address = tab.Page.Url;
        await CheckAsync(tab.Page, First);
        await CheckAsync(tab.Page, $"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]");

        await tab.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar no material" }).FillAsync("zqx");
        await tab.Page.Keyboard.PressAsync("Enter");
        await Expect(tab.Page.Locator(".sample__text").First).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        _ = await tab.Page.GotoAsync("/");
        _ = await tab.Page.GotoAsync(address);
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator($"input[name={MarkingForm.PrincipalField}][value=zqx-cat-a]")).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).Not.ToBeCheckedAsync();
    }

    [Fact]
    public async Task MarksSurviveAClosedBrowser()
    {
        string address;
        await using (var closed = await OpenAsync())
        {
            address = new Uri(closed.Page.Url).AbsolutePath;
            await CheckAsync(closed.Page, First);
            await CheckAsync(closed.Page, Second);
        }

        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, address);

        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).ToBeCheckedAsync();
    }

    [Fact]
    public async Task MarkMadeWithTheConnectionDownIsSentWhenItIsBack()
    {
        await using var tab = await OpenAsync();
        await tab.DisconnectAsync();
        await tab.RunAndWaitForTheDropAsync(() => tab.Page.Locator(First).CheckAsync());

        var kept = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.Context.SetOfflineAsync(false), response => response.Request.Method == "PUT");
        _ = await tab.Page.ReloadAsync();

        Assert.Equal(204, kept.Status);
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
    }

    [Fact]
    public async Task DroppedDraftIsSentAgainAsThePageIsLeft()
    {
        await using var tab = await OpenAsync();
        var address = tab.Page.Url;
        await tab.DropFirstAsync("**/rascunho");
        await tab.RunAndWaitForTheDropAsync(() => tab.Page.Locator(First).CheckAsync());

        _ = await tab.Page.GotoAsync("/");
        await WaitForTheDraftAsync(address, "zqx-cat-a");
        _ = await tab.Page.GotoAsync(address);

        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
    }

    [Fact]
    public async Task DroppedDraftIsSentAgainWithTheNextMark()
    {
        await using var tab = await OpenAsync();
        await tab.DropFirstAsync("**/rascunho");
        await tab.RunAndWaitForTheDropAsync(() => tab.Page.Locator(First).CheckAsync());

        var kept = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.Locator(Second).CheckAsync(), response => response.Request.Method == "PUT");
        _ = await tab.Page.ReloadAsync();

        Assert.Equal(204, kept.Status);
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).ToBeCheckedAsync();
    }

    // The network holds the first sending, and the second mark waits behind it when the person changes to the whole conversation.
    [Fact]
    public async Task MarkThatWaitsWhenTheLevelChangesIsKeptInTheDraftOfTheMessage()
    {
        await using var tab = await OpenAsync();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await changed.Task;
            await route.ContinueAsync();
        });

        await tab.Page.Locator(First).CheckAsync();
        await tab.Page.Locator(Second).CheckAsync();
        await tab.Page.GetByRole(AriaRole.Radio, new() { Name = "Conversa inteira" }).CheckAsync();
        changed.SetResult();

        await WaitForTheDraftAsync(tab.Page.Url, "zqx-cat-a\nzqx-cat-a1", whole: true);
        await WaitForTheDraftAsync(tab.Page.Url, "zqx-cat-a\nzqx-cat-a1");
    }

    [Fact]
    public async Task PageReloadedRightAfterTheMarksShowsThem()
    {
        await using var tab = await OpenAsync();
        var address = tab.Page.Url;
        var kept = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await tab.Page.RouteAsync(address, async route =>
        {
            await kept.Task;
            await route.ContinueAsync();
        });

        _ = await tab.Page.EvaluateAsync($"() => {{ document.querySelector('{First}').click(); document.querySelector('{Second}').click(); setTimeout(() => location.reload()); }}");
        await WaitForTheDraftAsync(address, "zqx-cat-a\nzqx-cat-a1");
        kept.SetResult();

        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).ToBeCheckedAsync();
    }

    // The network holds the sending until the page is asked again.
    [Fact]
    public async Task SendingThatArrivesAfterThePageIsAskedAgainIsShownByItAndNamedWithNoMark()
    {
        await using var tab = await OpenAsync();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var named = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Page.Request += (sender, request) => _ = request.IsNavigationRequest && asked.TrySetResult();
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await asked.Task;
            _ = named.TrySetResult((await tab.Page.Context.CookiesAsync()).Single(cookie => cookie.Name.Contains("-rascunho-", StringComparison.Ordinal)).Value);
            await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
            await route.ContinueAsync();
        });

        _ = await tab.Page.EvaluateAsync($"() => {{ document.querySelector('{First}').click(); setTimeout(() => location.reload()); }}");

        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToBeVisibleAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        Assert.Matches("^[0-9]+(-[0-9]+){3}:1$", await named.Task);
    }

    [Fact]
    public async Task PageLoadedAgainWithoutTheLastMarksSaysSoUntilOneArrives()
    {
        await using var tab = await OpenAsync();
        var warning = tab.Page.GetByText("As últimas marcas ainda não chegaram; recarregue.");
        await tab.DropAsync("**/rascunho");
        await tab.Page.Locator(First).CheckAsync();

        _ = await tab.Page.ReloadAsync();
        await Expect(warning).ToBeVisibleAsync();
        await tab.Page.UnrouteAsync("**/rascunho");
        _ = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.Locator(Second).CheckAsync(), response => response.Request.Method == "PUT");
        _ = await tab.Page.WaitForFunctionAsync("() => !document.cookie.includes('-rascunho-')");
        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.Locator(Second)).ToBeCheckedAsync();
        await Expect(warning).ToHaveCountAsync(0);
    }

    // Each load of the page counts from the start, so it is told apart by a name of its own.
    [Fact]
    public async Task EachSendingOfTheDraftSaysItsPageAndComesAfterTheOneBefore()
    {
        await using var tab = await OpenAsync();
        var sent = new List<string[]>();
        tab.Page.Request += (_, request) =>
        {
            if (request.Method == "PUT")
            {
                sent.Add(System.Web.HttpUtility.ParseQueryString(request.PostData ?? string.Empty)[MarkingForm.OrderField]?.Split(':') ?? []);
            }
        };

        foreach (var mark in new[] { First, Second })
        {
            _ = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.ClickAsync(mark), response => response.Request.Method == "PUT");
        }

        _ = await tab.Page.ReloadAsync();
        _ = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.ClickAsync(Second), response => response.Request.Method == "PUT");

        Assert.Equal(["1", "2", "1"], sent.Select(place => place[^1]));
        Assert.Equal(sent[0][0], sent[1][0]);
        Assert.NotEqual(sent[0][0], sent[2][0]);
    }

    [Fact]
    public async Task RecordingAskedWhileTheDraftIsOnItsWayKeepsItsPlaceWhenARegionIsAskedNext()
    {
        await using var tab = await OpenAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await held.Task;
            await route.ContinueAsync();
        });
        await Option(tab.Page).CheckAsync();
        await Reasons(tab.Page).First.CheckAsync();
        await tab.Page.Locator("#gravar").ClickAsync();
        await tab.Page.Locator("#criterios").ClickAsync();

        held.SetResult();

        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task RecordingWithTheConnectionDownLosesNoMark()
    {
        await using var tab = await OpenAsync();
        var reason = tab.Page.Locator($"input[name={MarkingForm.ReasonField}] >> nth=0");
        await tab.DisconnectAsync();
        await Option(tab.Page).CheckAsync();
        await reason.CheckAsync();
        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.GetByText(MarkingForm.Disconnected)).ToBeVisibleAsync();
        await Expect(reason).ToBeCheckedAsync();
        var kept = await tab.Page.RunAndWaitForResponseAsync(() => tab.Page.Context.SetOfflineAsync(false), response => response.Request.Method == "PUT");
        _ = await tab.Page.ReloadAsync();

        Assert.Equal(204, kept.Status);
        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToBeVisibleAsync();
        await Expect(reason).ToBeCheckedAsync();
        await tab.Page.Locator("#gravar").ClickAsync();
        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task FormLeavesOnlyAfterItsLastChangeArrived()
    {
        await using var tab = await OpenAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new ConcurrentQueue<string>();
        tab.Page.Request += (_, request) =>
        {
            if (request.Method != "GET")
            {
                sent.Enqueue(request.Method);
            }
        };
        await tab.Page.RouteAsync("**/rascunho", async route =>
        {
            await held.Task;
            await route.ContinueAsync();
        });
        await Option(tab.Page).CheckAsync();
        await tab.Page.Locator($"input[name={MarkingForm.ReasonField}] >> nth=0").CheckAsync();
        await tab.Page.Locator("#gravar").ClickAsync();

        held.SetResult();

        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();
        Assert.Equal(["PUT", "PUT", "POST"], sent);
    }

    [Fact]
    public async Task ResumedDraftSaysItWasNotRecorded()
    {
        await using var tab = await OpenAsync();
        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToHaveCountAsync(0);
        await CheckAsync(tab.Page, "#" + MarkingForm.UndecidedField);
        await CheckAsync(tab.Page, $"input[name={MarkingForm.ReasonField}] >> nth=0");

        _ = await tab.Page.ReloadAsync();

        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("ainda não foi gravado")).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToHaveCountAsync(0);
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-rascunho");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-rascunho");

        await tab.Page.Locator("#gravar").ClickAsync();

        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText(MarkingForm.Draft)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task WarningLeadsToTheOtherLevel()
    {
        await using var tab = await OpenAsync();
        await CheckAsync(tab.Page, First);
        await CheckAsync(tab.Page, $"input[name={MarkingForm.LevelField}][value={MarkingForm.WholeLevel}]");
        await CheckAsync(tab.Page, Second);
        await WaitForTheDraftAsync(tab.Page.Url, "zqx-cat-a\nzqx-cat-a1", whole: true);

        _ = await tab.Page.ReloadAsync();
        await Expect(Levels(tab.Page).Last).ToBeCheckedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-outro-nivel");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-outro-nivel");
        await tab.Page.GetByRole(AriaRole.Link, new() { Name = "Ver essas marcas" }).ClickAsync();

        await Expect(Levels(tab.Page).First).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(First)).ToBeCheckedAsync();
        await Expect(tab.Page.Locator(Second)).Not.ToBeCheckedAsync();
    }

    [Fact]
    public async Task ItemRecordedReopensOnlyForTheWholeAndIsAccessible()
    {
        await using var tab = await OpenAsync();
        var address = tab.Page.Url;
        await CheckAsync(tab.Page, "#" + MarkingForm.UndecidedField);
        await CheckAsync(tab.Page, $"input[name={MarkingForm.ReasonField}] >> nth=0");
        await CheckAsync(tab.Page, $"input[name={MarkingForm.LevelField}][value={MarkingForm.WholeLevel}]");
        _ = await tab.Page.ReloadAsync();
        await tab.Page.GetByRole(AriaRole.Link, new() { Name = "Ver essas marcas" }).ClickAsync();
        await Expect(Levels(tab.Page).First).ToBeCheckedAsync();
        await tab.Page.Locator("#gravar").ClickAsync();
        await Expect(tab.Page.GetByText(WorkListScreen.RecordedNow)).ToBeVisibleAsync();

        _ = await tab.Page.GotoAsync(address);

        await Expect(Levels(tab.Page)).ToHaveCountAsync(1);
        await Expect(Levels(tab.Page)).ToHaveValueAsync(MarkingForm.WholeLevel);
        await Expect(Levels(tab.Page)).ToBeCheckedAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "anotacao-so-o-conjunto");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "anotacao-so-o-conjunto");
    }

    /// <summary>Checks the field given and waits for the server to have kept the draft it sends.</summary>
    private static async Task CheckAsync(IPage page, string field)
    {
        var kept = await page.RunAndWaitForResponseAsync(() => page.Locator(field).CheckAsync(), response => response.Request.Method == "PUT");
        Assert.Equal(204, kept.Status);
    }

    private static ILocator Levels(IPage page) => page.GetByRole(AriaRole.Radiogroup, new() { Name = "Alvo" }).GetByRole(AriaRole.Radio);

    private static ILocator Option(IPage page) => page.GetByRole(AriaRole.Checkbox, new() { Name = "Não foi possível decidir" });

    /// <summary>The reasons the page shows; those it hides have no role to be found by.</summary>
    private static ILocator Reasons(IPage page) => page.GetByRole(AriaRole.Radiogroup, new() { Name = "Motivo" }).GetByRole(AriaRole.Radio);

    /// <summary>What takes the focus in the text and the form from where it is, with the key given, until the focus leaves them.</summary>
    private static async Task<List<string>> FocusedAsync(IPage page, string key)
    {
        var reached = new List<string>();
        while (await page.EvaluateAsync<string?>(FocusInSight) is { } focused)
        {
            reached.Add(focused);
            await page.Keyboard.PressAsync(key);
        }

        return reached;
    }

    /// <summary>Waits up to ten seconds for the draft of the item of the address, at the level given, to have the categories given, and fails with the ones it has when it does not.</summary>
    private async Task WaitForTheDraftAsync(string address, string categories, bool whole = false)
    {
        await using var source = NpgsqlDataSource.Create(reversal.Host.Database.SuperuserConnectionString);
        await using var command = source.CreateCommand("SELECT categories FROM content.annotation_draft WHERE item_id = @item AND whole = @whole");
        _ = command.Parameters.AddWithValue("item", long.Parse(new Uri(address).Segments[^1], CultureInfo.InvariantCulture));
        _ = command.Parameters.AddWithValue("whole", whole);
        var until = DateTimeOffset.UtcNow.AddSeconds(10);
        string? kept;
        while ((kept = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string) != categories && DateTimeOffset.UtcNow < until)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }

        Assert.Equal(categories, kept);
    }

    private async Task<BrowserTab> OpenAsync()
    {
        var items = await reversal.Case.ConversationAsync(Messages);
        var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Annotator, ScreenPaths.MarkingItemOf(items[0]));
        await Expect(tab.Page.Locator($"#{MarkingForm.Id}")).ToBeVisibleAsync();
        return tab;
    }
}
