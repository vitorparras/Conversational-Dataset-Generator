using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Platform.Sessions;

namespace Core.Host.Tests;

/// <summary>
/// The page of the account and ending one session from it (issue 598, decision 0051), behind the real session gate and over the store of the test: the page lists the sessions of the asker
/// alone, and the act accepts only a session the list offers,
/// which leaves out the current one, so the form answers as the address of the confirmation does.
/// </summary>
public sealed class AccountScreensRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly string[] Columns = ["Aparelho", "Início", "Última atividade", "Ação"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheSessionsAreListedFromTheMostRecentlyUsedToTheOldestWhateverTheOrderOfTheStore()
    {
        var start = DateTimeOffset.Parse("2026-11-09T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var oldestUsedLast = new SessionListing("a", start, start.AddHours(3), Current: false, Device: "x");
        var newestUsedFirst = new SessionListing("b", start.AddHours(1), start.AddHours(1), Current: true, Device: "x");
        var middle = new SessionListing("c", start.AddHours(2), start.AddHours(2), Current: false, Device: "x");

        var listed = AccountScreensEndpoint.MostRecentFirst([oldestUsedLast, newestUsedFirst, middle]);

        Assert.Equal(["a", "c", "b"], listed.Select(session => session.ListingId));
    }

    [Fact]
    public async Task TheActEndsAnotherSessionOfTheAskerAndTakesTheBrowserBackToTheAccount()
    {
        await using var host = await StartAsync();
        var mine = host.Sessions.Open(7);
        var other = host.Sessions.Open(7);
        var theirs = host.Sessions.Open(8);
        var listed = host.Sessions.ListOf(7, mine).Single(session => !session.Current).ListingId;

        using var request = Post(listed);
        using var answer = await host.SendAsync(request, mine, encrypted: true, Token);

        Assert.Equal(
            (HttpStatusCode.SeeOther, ScreenPaths.Account, 7L, null, 8L),
            (answer.StatusCode, answer.Headers.Location?.OriginalString, host.Sessions.Resolve(mine), host.Sessions.Resolve(other), host.Sessions.Resolve(theirs)));
    }

    [Fact]
    public async Task TheActRefusesTheCurrentSessionAsTheListDoesNotOfferItAndTheSessionStaysOpen()
    {
        await using var host = await StartAsync();
        var mine = host.Sessions.Open(7);
        _ = host.Sessions.Open(7);
        var current = host.Sessions.ListOf(7, mine).Single(session => session.Current).ListingId;

        using var request = Post(current);
        using var answer = await host.SendAsync(request, mine, encrypted: true, Token);

        Assert.Equal((HttpStatusCode.NotFound, 7L), (answer.StatusCode, host.Sessions.Resolve(mine)));
    }

    [Fact]
    public async Task TheActRefusesASessionOfAnotherPersonAndAnIdentifierThatIsNoListingAndEndsNothing()
    {
        await using var host = await StartAsync();
        var mine = host.Sessions.Open(7);
        var theirs = host.Sessions.Open(8);
        var theirListing = host.Sessions.ListOf(8, theirs).Single().ListingId;

        using var ofAnother = Post(theirListing);
        using var byIdentifier = Post(theirs);
        using var first = await host.SendAsync(ofAnother, mine, encrypted: true, Token);
        using var second = await host.SendAsync(byIdentifier, mine, encrypted: true, Token);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, 8L), (first.StatusCode, second.StatusCode, host.Sessions.Resolve(theirs)));
    }

    [Fact]
    public async Task TheAccountListsTheSessionsOfTheAskerOnlyWithTheCurrentOneMarkedAndNoSessionIdentifier()
    {
        await using var host = await StartAsync();
        var mine = host.Sessions.Open(7, "zqx-aparelho-a");
        var also = host.Sessions.Open(7, "zqx-aparelho-b");
        var theirs = host.Sessions.Open(8, "zqx-aparelho-c");

        using var request = Page(ScreenPaths.Account);
        using var answer = await host.SendAsync(request, mine, encrypted: true, Token);

        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(["zqx-aparelho-a", "zqx-aparelho-b"], Cells(page, "Aparelho").Order(StringComparer.Ordinal));
        _ = Assert.Single(Cells(page, "Ação"), cell => cell.Contains("Esta sessão", StringComparison.Ordinal));
        Assert.Equal(Columns, Headers(page));
        Assert.All([mine, also, theirs], identifier => Assert.DoesNotContain(identifier, page, StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithNoSessionTheAccountTheEndAndTheChangeAnswerUnauthorizedToARequestThatIsNoPage()
    {
        await using var host = await StartAsync();

        using var end = Form(ScreenPaths.AccountEnd, SessionEndScreen.SessionField);
        using var change = Form(ScreenPaths.AccountChange, PasswordScreen.CurrentField);

        using var listed = await host.GetAsync(ScreenPaths.Account, identifier: null, encrypted: true, Token);
        using var ended = await host.SendAsync(end, identifier: null, encrypted: true, Token);
        using var changed = await host.SendAsync(change, identifier: null, encrypted: true, Token);

        Assert.Equal(3, new[] { listed, ended, changed }.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheChangeOfThePasswordSaysThatTheHostCannot()
    {
        await using var host = await StartAsync();
        var mine = host.Sessions.Open(7);
        using var change = Form(ScreenPaths.AccountChange, PasswordScreen.CurrentField);

        using var changed = await host.SendAsync(change, mine, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, changed.StatusCode);
    }

    /// <summary>The columns the cells of the list of sessions name, each once, in the order the page shows them.</summary>
    private static IEnumerable<string> Headers(string page) =>
        Regex.Matches(page, "data-header=\"(?<column>[^\"]+)\"", RegexOptions.None, Timeout).Select(match => match.Groups["column"].Value).Distinct();

    /// <summary>What the cells of the column say, one per session listed.</summary>
    private static IEnumerable<string> Cells(string page, string column) =>
        Regex.Matches(page, $"data-header=\"{column}\"[^>]*>(?<cell>.*?)</t[hd]>", RegexOptions.Singleline, Timeout).Select(match => match.Groups["cell"].Value);

    private static HttpRequestMessage Page(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        return request;
    }

    /// <summary>A form with one field, posted by a client that does not ask for a page.</summary>
    private static HttpRequestMessage Form(string path, string field) =>
        new(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new FormUrlEncodedContent([KeyValuePair.Create(field, "zqx-valor")]) };

    private static HttpRequestMessage Post(string listed)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.AccountEnd, UriKind.Relative))
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>(SessionEndScreen.SessionField, listed)]),
        };
        request.Headers.Accept.ParseAdd(Browser);
        return request;
    }

    private static Task<SessionedHost> StartAsync() => SessionedHost.StartAsync(services => services, AccountScreensEndpoint.Map, Token);

    [Fact]
    public async Task TheAccountShowsEachSessionWithItsBrowserAndSystemAndMarksTheCurrentOne()
    {
        await using var host = await StartAsync();
        _ = host.Sessions.Open(7, "Firefox no Windows");
        var mine = host.Sessions.Open(7, "Chrome no Android");

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ScreenPaths.Account, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var answer = await host.SendAsync(request, mine, encrypted: true, Token);
        var page = await answer.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("Aparelho", page, StringComparison.Ordinal);
        Assert.Contains("Firefox no Windows", page, StringComparison.Ordinal);
        Assert.Contains("Chrome no Android", page, StringComparison.Ordinal);
        Assert.Contains("Esta sessão", page, StringComparison.Ordinal);
        Assert.True(page.IndexOf("Aparelho", StringComparison.Ordinal) < page.IndexOf("In&#xED;cio", StringComparison.Ordinal));
    }
}
