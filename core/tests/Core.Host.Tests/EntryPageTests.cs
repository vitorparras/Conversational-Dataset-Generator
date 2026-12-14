using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The entry and the exit as a browser walks them (#592 and #593), in process and over a real database: the form of the entry, the same refusal for a name nobody goes by and a wrong
/// password, the name given back and the password never, the registry empty said and unsaid, the exit that ends the session on the server, and no password in an address, a log or an answer.
/// A session that expired leads to the entry and back to the page asked for (#493): only to a path of this host, a form posted after the expiry is never done, and what was recorded
/// before it stays as it was.
/// </summary>
public sealed class EntryPageTests
{
    private const string Refusal = "Nome ou senha não conferem";
    private const string CookieName = "__Host-sessao";
    private const string BrowserAccept = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Expired = "Sua sessão venceu: entre de novo para voltar aonde estava.";
    private const string Kept = "zqx-guardado-antes@example.test";

    [Fact]
    public async Task TheEntryPageIsServedWithNoSessionAsAWholePageThatNothingKeeps()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        using var response = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.SignIn), identifier: null, encrypted: true, cancellationToken);
        var page = await response.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal((HttpStatusCode.OK, "no-store"), (response.StatusCode, response.Headers.CacheControl?.ToString()));
        Assert.Contains($"action=\"{ScreenPaths.SignIn}\"", page, StringComparison.Ordinal);
        Assert.Contains($"name=\"{SignInScreen.NameField}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Refusal, page, StringComparison.Ordinal);
        Assert.DoesNotContain(Expired, WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        Assert.DoesNotContain($"name=\"{SignInScreen.ReturnField}\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANameNobodyGoesByAndAWrongPasswordGetTheSameRefusalWithTheNameBackAndNoPassword()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var stranger = $"zqx-ninguem-{Guid.NewGuid():N}";
        var wrong = $"zqx-errada-{Guid.NewGuid():N}";

        var unknown = await EnterAsync(entry, stranger, wrong, cancellationToken);
        var misspelled = await EnterAsync(entry, entry.Name, wrong, cancellationToken);

        Assert.All([unknown, misspelled], answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.All([unknown, misspelled], answer => Assert.Contains(Refusal, answer.Page, StringComparison.Ordinal));
        Assert.Contains($"value=\"{stranger}\"", unknown.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{entry.Name}\"", misspelled.Page, StringComparison.Ordinal);
        Assert.Equal(unknown.Page.Replace(stranger, "NOME", StringComparison.Ordinal), misspelled.Page.Replace(entry.Name, "NOME", StringComparison.Ordinal));
        Assert.DoesNotContain(wrong, unknown.Page + misspelled.Page, StringComparison.Ordinal);
        Assert.Empty(unknown.Cookies.Concat(misspelled.Cookies));
    }

    [Fact]
    public async Task TheRegistryEmptyIsSaidOnTheEntryAndIsNotSaidOnceThereIsAPerson()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var empty = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        await using var filled = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        var before = await PageAsync(empty, cancellationToken);
        var after = await PageAsync(filled, cancellationToken);

        Assert.Contains("cadastro vazio", before, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"href=\"{ScreenPaths.FirstOperator}\"", before, StringComparison.Ordinal);
        Assert.DoesNotContain("create-person", before, StringComparison.Ordinal);
        Assert.DoesNotContain("cadastro vazio", after, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ScreenPaths.FirstOperator, after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithTheRegistryEmptyButNoCodeWrittenTheEntryOffersNoWayToTheFirstPerson()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken, codeFolderMissing: true);

        var page = await PageAsync(entry, cancellationToken);

        Assert.DoesNotContain(ScreenPaths.FirstOperator, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRightNameAndPasswordOpenASessionAndTakeTheBrowserToTheHomeWithTheExitInTheHeader()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        var entered = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken);
        var identifier = Identifier(entered);
        using var home = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.Home), identifier, encrypted: true, cancellationToken);
        var page = await home.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Home), (entered.Status, entered.Location));
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains($"action=\"{ScreenPaths.SignOut}\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheExitEndsTheSessionOnTheServerAndTheIdentifierPresentedAgainIsAnAnswerWithNoSession()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var identifier = Identifier(await EnterAsync(entry, entry.Name, entry.Password, cancellationToken));
        using var probe = await entry.Host.GetAsync(SessionEndpoint.Route, identifier, encrypted: true, cancellationToken);

        using var left = await entry.Host.SendAsync(Request(HttpMethod.Post, ScreenPaths.SignOut), identifier, encrypted: true, cancellationToken);
        using var again = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.Home), identifier, encrypted: true, cancellationToken);
        using var json = await entry.Host.GetAsync(SessionEndpoint.Route, identifier, encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, probe.StatusCode);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.SignIn), (left.StatusCode, left.Headers.Location?.OriginalString));
        Assert.Contains(left.Headers.GetValues("Set-Cookie"), line => line.StartsWith($"{CookieName}=;", StringComparison.Ordinal));
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.SignIn}?volta=%2F"), (again.StatusCode, again.Headers.Location?.OriginalString));
        Assert.Equal(HttpStatusCode.Unauthorized, json.StatusCode);
    }

    [Fact]
    public async Task ThePasswordIsInNoAddressNoAnswerAndNoLineOfTheLog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var wrong = $"zqx-errada-{Guid.NewGuid():N}";

        var refused = await EnterAsync(entry, entry.Name, wrong, cancellationToken);
        var accepted = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken);
        var seen = string.Concat(refused.Everything, accepted.Everything, string.Join('\n', entry.Log.Lines));

        Assert.DoesNotContain(wrong, seen, StringComparison.Ordinal);
        Assert.DoesNotContain(entry.Password, seen, StringComparison.Ordinal);
        Assert.NotEmpty(entry.Log.Lines);
    }

    [Fact]
    public async Task TheAgentOfTheEntryIsKeptAsAShortDescriptionOnlyAndTheLogNeverHasIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        const string Marked = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:999.1) Gecko/20100101 Firefox/999.1 zqxmarca";

        var entered = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken, Marked);
        var person = entry.Host.Sessions.Resolve(Identifier(entered)) ?? throw new InvalidOperationException("The entry opened no session.");
        var listed = Assert.Single(entry.Host.Sessions.ListOf(person, null));
        var log = string.Join("\n", entry.Log.Lines);

        Assert.Equal("Firefox no Windows", listed.Device);
        Assert.DoesNotContain("zqxmarca", entered.Everything + log, StringComparison.Ordinal);
        Assert.DoesNotContain("999.1", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExpiredPageRequestKeepsTheOriginAndReturnsAfterEntry()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var expired = Identifier(await EnterAsync(entry, entry.Name, entry.Password, cancellationToken));
        entry.Host.Sessions.Close(expired);
        var origin = $"{ScreenPaths.AccountEmail}?zqx=1";

        using var refused = await entry.Host.SendAsync(Request(HttpMethod.Get, origin), expired, encrypted: true, cancellationToken);
        var signIn = refused.Headers.Location?.OriginalString ?? string.Empty;
        using var shown = await entry.Host.SendAsync(Request(HttpMethod.Get, signIn), expired, encrypted: true, cancellationToken);
        var page = WebUtility.HtmlDecode(await shown.Content.ReadAsStringAsync(cancellationToken));
        var mistyped = await EnterAsync(entry, entry.Name, $"zqx-errada-{Guid.NewGuid():N}", cancellationToken, origin: origin);
        var entered = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken, origin: origin);

        Assert.Equal((HttpStatusCode.SeeOther, "/entrada?volta=%2Fminha-conta%2Femail%3Fzqx%3D1"), (refused.StatusCode, signIn));
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.Contains(Expired, page, StringComparison.Ordinal);
        Assert.Contains($"name=\"{SignInScreen.ReturnField}\" value=\"{origin}\"", page, StringComparison.Ordinal);
        Assert.Contains($"name=\"{SignInScreen.ReturnField}\" value=\"{origin}\"", WebUtility.HtmlDecode(mistyped.Page), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, origin), (entered.Status, entered.Location));
    }

    [Theory]
    [InlineData("https://zqx.example/minha-conta")]
    [InlineData("//zqx.example/minha-conta")]
    [InlineData("/\\zqx.example/minha-conta")]
    [InlineData("zqx-sem-barra")]
    [InlineData("/minha-conta\r\nSet-Cookie: zqx=1")]
    [InlineData("/minha-conta/çzqx")]
    public async Task OriginWithAnotherHostOrTwoSlashesIsIgnored(string origin)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        using var shown = await entry.Host.SendAsync(Request(HttpMethod.Get, $"{ScreenPaths.SignIn}?volta={Uri.EscapeDataString(origin)}"), identifier: null, encrypted: true, cancellationToken);
        var page = await shown.Content.ReadAsStringAsync(cancellationToken);
        var entered = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken, origin: origin);

        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.DoesNotContain($"name=\"{SignInScreen.ReturnField}\"", page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Home), (entered.Status, entered.Location));
    }

    [Fact]
    public async Task ExpiredPostReturnsAsGetAndIsNotRepeated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var first = Identifier(await EnterAsync(entry, entry.Name, entry.Password, cancellationToken));
        var saved = await SaveEmailAsync(entry, first, Kept, cancellationToken);
        entry.Host.Sessions.Close(first);

        var refused = await SaveEmailAsync(entry, first, "zqx-depois@example.test", cancellationToken);
        var entered = await EnterAsync(entry, entry.Name, entry.Password, cancellationToken, origin: ScreenPaths.AccountEmail);
        using var back = await entry.Host.SendAsync(Request(HttpMethod.Get, entered.Location ?? string.Empty), Identifier(entered), encrypted: true, cancellationToken);
        var page = await back.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(HttpStatusCode.SeeOther, saved.Status);
        Assert.Equal((HttpStatusCode.SeeOther, "/entrada?volta=%2Fminha-conta%2Femail"), (refused.Status, refused.Location));
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.AccountEmail), (entered.Status, entered.Location));
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.Contains($"value=\"{Kept}\"", page, StringComparison.Ordinal);
        Assert.Equal([Kept], await entry.Database.FirstColumnAsOwnerAsync("SELECT address FROM public.person_email"));
    }

    [Fact]
    public async Task WhatWasRecordedBeforeExpiryStaysWhole()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);
        var first = Identifier(await EnterAsync(entry, entry.Name, entry.Password, cancellationToken));
        var saved = await SaveEmailAsync(entry, first, Kept, cancellationToken);

        entry.Host.Sessions.Close(first);
        using var refused = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.AccountEmail), first, encrypted: true, cancellationToken);
        var again = Identifier(await EnterAsync(entry, entry.Name, entry.Password, cancellationToken, origin: ScreenPaths.AccountEmail));
        using var shown = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.AccountEmail), again, encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.SeeOther, saved.Status);
        Assert.Equal(HttpStatusCode.SeeOther, refused.StatusCode);
        Assert.Contains($"value=\"{Kept}\"", await shown.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);
        Assert.Equal([Kept], await entry.Database.FirstColumnAsOwnerAsync("SELECT address FROM public.person_email"));
    }

    private static async Task<Answer> SaveEmailAsync(EntryPagesHost entry, string identifier, string address, CancellationToken cancellationToken)
    {
        var form = Request(HttpMethod.Post, ScreenPaths.AccountEmail);
        form.Content = new FormUrlEncodedContent([KeyValuePair.Create(AccountEmailScreen.EmailField, address)]);
        using var response = await entry.Host.SendAsync(form, identifier, encrypted: true, cancellationToken);
        return new Answer(response.StatusCode, response.Headers.Location?.OriginalString, await response.Content.ReadAsStringAsync(cancellationToken), [], string.Empty);
    }

    private static HttpRequestMessage Request(HttpMethod method, string route)
    {
        var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(BrowserAccept);
        return request;
    }

    private static string Identifier(Answer entered)
    {
        var line = Assert.Single(entered.Cookies, cookie => cookie.StartsWith($"{CookieName}=", StringComparison.Ordinal));
        return line[(CookieName.Length + 1)..line.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<string> PageAsync(EntryPagesHost entry, CancellationToken cancellationToken)
    {
        using var response = await entry.Host.SendAsync(Request(HttpMethod.Get, ScreenPaths.SignIn), identifier: null, encrypted: true, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>The form of the entry sent as a browser sends it: the name and the password in the body, as a form.</summary>
    private static async Task<Answer> EnterAsync(EntryPagesHost entry, string name, string password, CancellationToken cancellationToken, string? userAgent = null, string? origin = null)
    {
        var form = Request(HttpMethod.Post, ScreenPaths.SignIn);
        List<KeyValuePair<string, string>> fields = [KeyValuePair.Create(SignInScreen.NameField, name), KeyValuePair.Create(SignInScreen.SecretField, password)];
        if (origin is not null)
        {
            fields.Add(KeyValuePair.Create(SignInScreen.ReturnField, origin));
        }

        form.Content = new FormUrlEncodedContent(fields);
        if (userAgent is not null)
        {
            _ = form.Headers.UserAgent.TryParseAdd(userAgent);
        }

        using var response = await entry.Host.SendAsync(form, identifier: null, encrypted: true, cancellationToken);
        return new Answer(
            response.StatusCode,
            response.Headers.Location?.OriginalString,
            await response.Content.ReadAsStringAsync(cancellationToken),
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? [.. cookies] : [],
            response.Headers.ToString());
    }

    private sealed record Answer(HttpStatusCode Status, string? Location, string Page, IReadOnlyList<string> Cookies, string Headers)
    {
        public string Everything => $"{Page}\n{Headers}";
    }
}
