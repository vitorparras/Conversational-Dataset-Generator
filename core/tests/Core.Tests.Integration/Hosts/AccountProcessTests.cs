using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The sessions and the own password of the person of the session (issues 597 and 598), on the built host over a database of its own, through the page of the account and its forms: the page
/// names the sessions by an identifier that is not the session's, ending one makes the server refuse it at once, the change checks the current password, counts a refusal in the delay of the entry,
/// ends the other sessions, keeps the one that asked, and the event says who and how many, never a password. Only the status, the page and the rows are looked at.
/// </summary>
[Trait("Category", "Database")]
public sealed class AccountProcessTests
{
    private const string Account = "/minha-conta";
    private const string End = "/minha-conta/sessoes/encerrar";
    private const string Change = "/minha-conta/senha";
    private const string Notice = "__Host-feito=";
    private const string Replacement = "ZQX-replacement-secret-5521";
    private const string Wrong = "ZQX-wrong-secret-9042";
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly string[] Columns = ["Aparelho", "Início", "Última atividade", "Ação"];

    [DatabaseFact]
    public async Task TheAccountListsTheSessionsOfThePersonWithTheCurrentOneMarkedAndNeitherTheSessionIdentifierNorTheNetwork()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var other = await host.EnterAsync(host.Name, host.Password, Token);

        using var listed = await host.GetAsync(Account, Token);

        var page = WebUtility.HtmlDecode(await listed.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Equal(2, Cells(page, "Aparelho").Count());
        _ = Assert.Single(Cells(page, "Ação"), cell => cell.Contains("Esta sessão", StringComparison.Ordinal));
        Assert.Equal(Columns, Headers(page));
        Assert.DoesNotContain(host.Identifier, page, StringComparison.Ordinal);
        Assert.DoesNotContain(other!, page, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EndingASessionByItsListingIdentifierMakesTheServerRefuseItAtOnceAndLeavesTheOthers()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var other = await host.EnterAsync(host.Name, host.Password, Token);
        var id = await OtherListingAsync(host);

        using var ended = await host.PostFormAsAsync(End, Ending(id), host.Identifier, Token);
        using var refused = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, other, Token);
        using var kept = await host.GetAsync("/session", Token);

        Assert.Equal((HttpStatusCode.SeeOther, Account), (ended.StatusCode, ended.Headers.Location?.OriginalString));
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.NoContent), (refused.StatusCode, kept.StatusCode));
    }

    [DatabaseFact]
    public async Task TheSessionIdentifierEndsNothingWhenGivenInPlaceOfTheListingOne()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var other = await host.EnterAsync(host.Name, host.Password, Token);

        using var missing = await host.PostFormAsAsync(End, Ending(other!), host.Identifier, Token);
        using var held = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, other, Token);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NoContent), (missing.StatusCode, held.StatusCode));
    }

    [DatabaseFact]
    public async Task WithNoSessionTheAccountTheEndAndTheChangeAnswerUnauthorizedAndNothingIsWritten()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var before = await host.NumberAsSuperuserAsync("SELECT count(*) FROM public.custody_event", Token);

        var answers = new[]
        {
            await StatusAsync(host.SendAsAsync(HttpMethod.Get, Account, json: null, session: null, Token)),
            await StatusAsync(host.PostFormAsAsync(End, Ending("abc"), session: null, Token)),
            await StatusAsync(host.PostFormAsAsync(Change, Changing(host.Password, Replacement), session: null, Token)),
        };

        Assert.Equal(3, answers.Count(status => status == HttpStatusCode.Unauthorized));
        Assert.Equal(before, await host.NumberAsSuperuserAsync("SELECT count(*) FROM public.custody_event", Token));
    }

    [DatabaseFact]
    public async Task ARightCurrentPasswordChangesItEndsTheOtherSessionsKeepsTheOneThatAskedAndTheEventSaysHowMany()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var second = await host.EnterAsync(host.Name, host.Password, Token);
        var third = await host.EnterAsync(host.Name, host.Password, Token);
        var person = await host.NumberAsSuperuserAsync($"SELECT id FROM public.person WHERE name = '{host.Name}'", Token);

        using var changed = await host.PostFormAsAsync(Change, Changing(host.Password, Replacement), host.Identifier, Token);

        var answer = $"{changed.Headers}{await changed.Content.ReadAsStringAsync(Token)}";
        using var secondAfter = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, second, Token);
        using var thirdAfter = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, third, Token);
        using var current = await host.GetAsync("/session", Token);
        Assert.Equal((HttpStatusCode.SeeOther, Account), (changed.StatusCode, changed.Headers.Location?.OriginalString));
        Assert.EndsWith(":2", NoticeOf(changed), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.NoContent), (secondAfter.StatusCode, thirdAfter.StatusCode, current.StatusCode));
        Assert.NotNull(await host.EnterAsync(host.Name, Replacement, Token));
        Assert.Null(await host.EnterAsync(host.Name, host.Password, Token));
        Assert.Equal(1L, await host.NumberAsSuperuserAsync(Events(person, reference: "2"), Token));
        Assert.DoesNotContain(Replacement, answer, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Password, answer, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AWrongCurrentPasswordIsRefusedWithTheSameTextChangesNothingEndsNoSessionAndCountsInTheDelayOfTheEntry()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);
        var other = await host.EnterAsync(host.Name, host.Password, Token);
        var person = await host.NumberAsSuperuserAsync($"SELECT id FROM public.person WHERE name = '{host.Name}'", Token);

        using var refused = await host.PostFormAsAsync(Change, Changing(Wrong, Replacement), host.Identifier, Token);
        var watch = Stopwatch.StartNew();
        var entry = await host.EnterAsync(host.Name, Wrong, Token);
        watch.Stop();

        var page = WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(Token));
        using var held = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, other, Token);
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(["senha-atual"], FieldsInError(page));
        Assert.Equal("A senha atual não confere. Confira e tente de novo.", ErrorOf(page, "senha-atual"));
        Assert.Null(entry);
        Assert.True(watch.Elapsed >= FirstDelay, $"the refusal of the entry after a refused change waited only {watch.Elapsed}");
        Assert.Equal(HttpStatusCode.NoContent, held.StatusCode);
        Assert.Equal(0L, await host.NumberAsSuperuserAsync(Events(person, reference: null), Token));
        Assert.NotNull(await host.EnterAsync(host.Name, host.Password, Token));
    }

    [DatabaseFact]
    public async Task AnEmptyNewPasswordIsRefusedNamingTheFieldAndNothingIsChecked()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);

        using var refused = await host.PostFormAsAsync(Change, Changing(host.Password, string.Empty), host.Identifier, Token);

        var page = WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(["senha-nova"], FieldsInError(page));
        Assert.NotNull(await host.EnterAsync(host.Name, host.Password, Token));
    }

    [DatabaseFact]
    public async Task ACommonNewPasswordIsRefusedNamingTheFieldAndTheRule()
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup(), Token);

        using var refused = await host.PostFormAsAsync(Change, Changing(host.Password, "senhasenhasenha"), host.Identifier, Token);

        var page = WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(["senha-nova"], FieldsInError(page));
        Assert.Equal("A nova senha precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns.", ErrorOf(page, "senha-nova"));
        Assert.NotNull(await host.EnterAsync(host.Name, host.Password, Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Ending(string listed) => new(StringComparer.Ordinal) { ["sessao"] = listed };

    private static Dictionary<string, string> Changing(string current, string replacement) =>
        new(StringComparer.Ordinal) { ["senha-atual"] = current, ["senha-nova"] = replacement, ["senha-repetida"] = replacement };

    private static string Events(long person, string? reference) =>
        $"SELECT count(*) FROM public.custody_event WHERE step = 'password_changed' AND item_kind = 'person' AND item_id = {person} AND actor_person_id = {person}"
        + (reference is null ? string.Empty : $" AND reference = '{reference}'");

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    /// <summary>The columns the cells of the list of sessions name, each once, in the order the page shows them.</summary>
    private static IEnumerable<string> Headers(string page) =>
        Regex.Matches(page, "data-header=\"(?<column>[^\"]+)\"", RegexOptions.None, Timeout).Select(match => match.Groups["column"].Value).Distinct();

    /// <summary>What the cells of the column of the list of sessions say, one per session.</summary>
    private static IEnumerable<string> Cells(string page, string column) =>
        Regex.Matches(page, $"data-header=\"{column}\"[^>]*>(?<cell>.*?)</t[hd]>", RegexOptions.Singleline, Timeout).Select(match => match.Groups["cell"].Value);

    /// <summary>The fields the page marks as refused, by the identifier of their error.</summary>
    private static string[] FieldsInError(string page) =>
        [.. Regex.Matches(page, "id=\"(?<field>[^\"]+)-erro\"", RegexOptions.None, Timeout).Select(match => match.Groups["field"].Value)];

    private static string ErrorOf(string page, string field) =>
        Regex.Match(page, $"id=\"{field}-erro\"[^>]*>(?<reason>[^<]*)</p>", RegexOptions.None, Timeout).Groups["reason"].Value;

    /// <summary>What the act left for the page of the account to say, the act and how many sessions it ended.</summary>
    private static string NoticeOf(HttpResponseMessage answer)
    {
        var line = Assert.Single(answer.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith(Notice, StringComparison.Ordinal));
        return Uri.UnescapeDataString(line[Notice.Length..line.IndexOf(';', StringComparison.Ordinal)]);
    }

    /// <summary>The listing identifier of the one session that is not the current, read from the link the page offers to end it.</summary>
    private static async Task<string> OtherListingAsync(AuthenticatedHost host)
    {
        using var listed = await host.GetAsync(Account, Token);
        var page = WebUtility.HtmlDecode(await listed.Content.ReadAsStringAsync(Token));
        var link = Assert.Single(Regex.Matches(page, "encerrar\\?sessao=(?<listed>[^\"&]+)", RegexOptions.None, Timeout));
        return Uri.UnescapeDataString(link.Groups["listed"].Value);
    }
}
