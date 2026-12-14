using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The form that makes a person, the route of a session that deactivates one and the reset of the password by a link (issues 65, part 2, and 600), on the built host over a
/// database of its own: the author of each event is the person of the session, only the administration function acts, the last administrator stays, the person deactivated loses
/// the session and keeps what they signed, the password the person defines by the link is the one that opens, and a field not accepted is named. Only the status, the body and
/// the rows are looked at.
/// </summary>
[Trait("Category", "Database")]
public sealed class PeopleRoutesProcessTests
{
    private const string Secret = "ZQX-route-secret-8841";
    private const string Another = "ZQX-another-secret-3307";
    private const string Own = "ZQX-OWN-SECRET-1133";
    private const string Auditing = "Auditoria";
    private const string Make = "/pessoas/nova";
    private const string Registered = "__Host-cadastrada=";
    private const string NotARefusal = "public.custody_event WHERE step <> 'access_refused'";

    [DatabaseFact]
    public async Task Ca1TheThreeRoutesWriteTheirEventsWithTheAuthorTheSessionPerson()
    {
        await using var host = await AdministratorAsync();
        var admin = await IdOfAsync(host, host.Name);

        using var made = await host.PostFormAsAsync(Make, Person("zqx-made", Auditing, Secret), host.Identifier, Token);
        var id = IdFrom(made);
        using var reset = await ResetAsync(host, id);
        using var deactivated = await host.PostAsync($"/people/{id}/deactivate", "{}", Token);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.OK, HttpStatusCode.OK), (made.StatusCode, reset.StatusCode, deactivated.StatusCode));
        Assert.Equal(
            (1L, 1L, 1L, 1L),
            (await EventsAsync(host, "person_created", id, admin), await EventsAsync(host, "person_password_set", id, admin),
                await EventsAsync(host, "password_reset_issued", id, admin), await EventsAsync(host, "person_deactivated", id, admin)));
        Assert.Equal(0L, await CountAsync(host, $"public.custody_event WHERE item_id = {id} AND item_kind = 'person' AND actor_system"));
    }

    [DatabaseTheory]
    [InlineData("Anotação")]
    [InlineData("Auditoria")]
    public async Task Ca2APersonWithoutTheFunctionIsAnsweredAsARouteThatDoesNotExistAndOnlyTheRefusalsAreWritten(string function)
    {
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup { Function = function }, Token);
        var other = await CreatedBySystemAsync(host, "zqx-other");
        var before = (await CountAsync(host, "public.person"), await CountAsync(host, NotARefusal));

        var answers = new[]
        {
            await StatusAsync(host.PostFormAsAsync(Make, Person("zqx-new", Auditing, Secret), host.Identifier, Token)),
            await StatusAsync(host.PostAsync($"/people/{other}/deactivate", "{}", Token)),
            await StatusAsync(host.PostFormAsAsync($"/pessoas/{other}/reposicao", NoFields, host.Identifier, Token)),
        };

        Assert.Equal(3, answers.Count(status => status == HttpStatusCode.NotFound));
        Assert.Equal(before, (await CountAsync(host, "public.person"), await CountAsync(host, NotARefusal)));
        Assert.Equal(3L, await CountAsync(host, $"public.custody_event WHERE step = 'access_refused' AND actor_person_id = {await IdOfAsync(host, host.Name)}"));
    }

    [DatabaseFact]
    public async Task Ca2WithNoSessionTheThreeRoutesAnswerUnauthorizedAndNothingIsWritten()
    {
        await using var host = await AdministratorAsync();
        var before = await CountAsync(host, "public.custody_event");

        var answers = new[]
        {
            await StatusAsync(host.PostFormAsAsync(Make, Person("zqx-new", Auditing, Secret), session: null, Token)),
            await StatusAsync(host.SendAsAsync(HttpMethod.Post, "/people/1/deactivate", "{}", session: null, Token)),
            await StatusAsync(host.PostFormAsAsync("/pessoas/1/reposicao", NoFields, session: null, Token)),
        };

        Assert.Equal(3, answers.Count(status => status == HttpStatusCode.Unauthorized));
        Assert.Equal((before, 1L), (await CountAsync(host, "public.custody_event"), await CountAsync(host, "public.person")));
    }

    [DatabaseFact]
    public async Task Ca3TheLastActiveAdministratorIsNotDeactivatedAndTheReasonIsGiven()
    {
        await using var host = await AdministratorAsync();
        var admin = await IdOfAsync(host, host.Name);
        var before = await CountAsync(host, "public.custody_event");

        using var refused = await host.PostAsync($"/people/{admin}/deactivate", "{}", Token);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Administração técnica", await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal((1L, before), (await CountAsync(host, "public.person WHERE active"), await CountAsync(host, "public.custody_event")));
    }

    [DatabaseFact]
    public async Task APersonTheAdministrationMakesEntersWithThePasswordExpiredUntilTheyChangeIt()
    {
        await using var host = await AdministratorAsync();
        using var made = await host.PostFormAsAsync(Make, Person("zqx-born-expired", Auditing, Secret), host.Identifier, Token);
        var session = await host.EnterAsync("zqx-born-expired", Secret, Token);

        using var before = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, session, Token);
        using var changed = await host.PostFormAsAsync("/minha-conta/senha", OwnChange, session, Token);
        using var after = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, session, Token);

        Assert.Equal(
            (HttpStatusCode.SeeOther, HttpStatusCode.Forbidden, HttpStatusCode.SeeOther, HttpStatusCode.NoContent),
            (made.StatusCode, before.StatusCode, changed.StatusCode, after.StatusCode));
        Assert.Equal(
            ("application/problem+json", "Sua senha foi definida por outra pessoa. Troque-a para continuar."),
            (before.Content.Headers.ContentType?.MediaType, JsonDocument.Parse(await before.Content.ReadAsStringAsync(Token)).RootElement.GetProperty("detail").GetString()));
    }

    [DatabaseFact]
    public async Task Ca3WithAnotherAdministratorTheFirstMayBeDeactivatedAndThenTheLastIsKept()
    {
        await using var host = await AdministratorAsync();
        var first = await IdOfAsync(host, host.Name);
        using var made = await host.PostFormAsAsync(Make, Person("zqx-second-admin", PersonFunctions.Administration, Secret), host.Identifier, Token);
        var second = IdFrom(made);

        using var allowed = await host.PostAsync($"/people/{first}/deactivate", "{}", Token);
        var session = await EnterChangedAsync(host, "zqx-second-admin");
        using var kept = await host.SendAsAsync(HttpMethod.Post, $"/people/{second}/deactivate", "{}", session, Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (allowed.StatusCode, kept.StatusCode));
        Assert.Equal(1L, await CountAsync(host, "public.person WHERE active"));
    }

    [DatabaseFact]
    public async Task Ca4ThePersonDeactivatedLosesTheSessionAndTheEntryAndKeepsWhatTheySignedWithTheChainVerifying()
    {
        await using var host = await AdministratorAsync();
        using var made = await host.PostFormAsAsync(Make, Person("zqx-leaving", Auditing, Secret), host.Identifier, Token);
        var id = IdFrom(made);
        var session = await EnterChangedAsync(host, "zqx-leaving");
        await using var source = NpgsqlDataSource.Create(host.ApplicationConnectionString);
        // An act of the person that needs no grant: a reading of a text now names one, and this person holds none.
        Assert.Equal(CustodyOutcome.Appended, (await new CustodyChain(source).AppendAsync(CustodyEvent.BatchOpened(id, 7), Token)).Outcome);
        using var before = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, session, Token);

        using var deactivated = await host.PostAsync($"/people/{id}/deactivate", "{}", Token);
        using var after = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, session, Token);
        var entry = await host.EnterAsync("zqx-leaving", Own, Token);
        var verification = await new CustodyVerifier(source, TimeProvider.System).VerifyAsync(Token);

        Assert.NotNull(session);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.OK, HttpStatusCode.Unauthorized), (before.StatusCode, deactivated.StatusCode, after.StatusCode));
        Assert.Null(entry);
        Assert.Equal(1L, await CountAsync(host, $"public.custody_event WHERE step = 'batch_opened' AND item_id = 7 AND actor_person_id = {id}"));
        Assert.True(verification.Passed);
    }

    [DatabaseFact]
    public async Task Ca5ThePasswordDefinedByTheLinkOpensOnTheNextEntryAndTheOldOneNoLonger()
    {
        await using var host = await AdministratorAsync();
        using var made = await host.PostFormAsAsync(Make, Person("zqx-resetting", Auditing, Secret), host.Identifier, Token);
        var id = IdFrom(made);
        var oldSession = await host.EnterAsync("zqx-resetting", Secret, Token);

        using var reset = await ResetAsync(host, id);
        using var defined = await DefineAsync(host, reset, Another);
        var withNew = await host.EnterAsync("zqx-resetting", Another, Token);
        var withOld = await host.EnterAsync("zqx-resetting", Secret, Token);
        using var held = await host.SendAsAsync(HttpMethod.Get, "/session", json: null, oldSession, Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (reset.StatusCode, defined.StatusCode));
        Assert.NotNull(withNew);
        Assert.Null(withOld);
        Assert.Equal(HttpStatusCode.Unauthorized, held.StatusCode);
    }

    [DatabaseTheory]
    [InlineData("zqx-field", "Cozinheiro", Secret, 400, "pessoa-funcao")]
    [InlineData("", Auditing, Secret, 400, "pessoa-nome")]
    [InlineData("zqx-field", Auditing, "", 400, "pessoa-senha")]
    [InlineData("zqx-admin-name", Auditing, Secret, 409, "pessoa-nome")]
    public async Task Ca6AFieldNotAcceptedIsRefusedNamingItAndNothingIsWritten(string name, string function, string password, int status, string field)
    {
        await using var host = await AdministratorAsync();
        var theName = name == "zqx-admin-name" ? host.Name : name;
        var before = (await CountAsync(host, "public.person"), await CountAsync(host, "public.custody_event"));

        using var refused = await host.PostFormAsAsync(Make, Person(theName, function, password), host.Identifier, Token);

        var page = await refused.Content.ReadAsStringAsync(Token);
        Assert.Equal(status, (int)refused.StatusCode);
        Assert.Equal([field], FieldsInError(page));
        Assert.Equal(before, (await CountAsync(host, "public.person"), await CountAsync(host, "public.custody_event")));
    }

    [DatabaseFact]
    public async Task Ca7APasswordNotStoredAfterThePersonWasMadeAnswers500WithTheIdAndTheResetAndThePasswordDefinedByTheLinkOpens()
    {
        await using var host = await AdministratorAsync();
        _ = await ScalarAsync(
            host,
            """
            CREATE FUNCTION public.zqx_skip_credential() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NULL; END $$;
            CREATE TRIGGER zqx_skip BEFORE INSERT ON public.person_credential FOR EACH ROW EXECUTE FUNCTION public.zqx_skip_credential();
            """);

        using var unfinished = await host.PostFormAsAsync(Make, Person("zqx-unfinished", Auditing, Secret), host.Identifier, Token);

        var body = WebUtility.HtmlDecode(await unfinished.Content.ReadAsStringAsync(Token));
        var id = await IdOfAsync(host, "zqx-unfinished");
        Assert.Equal(HttpStatusCode.InternalServerError, unfinished.StatusCode);
        Assert.Contains($"id {id} e a senha não foi definida; reponha a senha dela pela tela Pessoas", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, body, StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync(host, $"public.person_credential WHERE person_id = {id}"));

        _ = await ScalarAsync(host, "DROP TRIGGER zqx_skip ON public.person_credential");
        using var reset = await ResetAsync(host, id);
        using var defined = await DefineAsync(host, reset, Secret);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (reset.StatusCode, defined.StatusCode));
        Assert.NotNull(await host.EnterAsync("zqx-unfinished", Secret, Token));
    }

    [DatabaseFact]
    public async Task ANoticeTheServerRefusesAnswers500AndThePasswordStays()
    {
        await using var host = await AdministratorAsync();
        using var made = await host.PostFormAsAsync(Make, Person("zqx-unnoticed", Auditing, Secret), host.Identifier, Token);
        var id = IdFrom(made);
        _ = await ScalarAsync(host, "ALTER TABLE public.person_notice ADD CONSTRAINT zqx_no_notice CHECK (false) NOT VALID");

        using var refused = await ResetAsync(host, id);

        Assert.Equal(HttpStatusCode.InternalServerError, refused.StatusCode);
        Assert.DoesNotContain("codigo=", await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync(host, $"public.password_reset_link WHERE person_id = {id}"));
        Assert.NotNull(await host.EnterAsync("zqx-unnoticed", Secret, Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<AuthenticatedHost> AdministratorAsync() =>
        AuthenticatedHost.StartAsync(new HostSetup { Function = PersonFunctions.Administration }, Token);

    [DatabaseFact]
    public async Task TheAdministratorAskingTheResetOfTheirOwnPasswordGetsTheAnswerOfARouteThatDoesNotExistAndNoLink()
    {
        await using var host = await AdministratorAsync();
        var admin = await IdOfAsync(host, host.Name);

        using var page = await host.SendAsAsync(HttpMethod.Get, $"/pessoas/{admin}/reposicao", json: null, host.Identifier, Token);
        using var reset = await ResetAsync(host, admin);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (page.StatusCode, reset.StatusCode));
        Assert.Equal(0L, await CountAsync(host, $"public.password_reset_link WHERE person_id = {admin}"));
    }

    [DatabaseFact]
    public async Task APostFromAPageShownBeforeAResetOfAPersonDeactivatedSinceTellsThePersonIsInactive()
    {
        await using var host = await AdministratorAsync();
        using var made = await host.PostFormAsAsync(Make, Person("zqx-reset-then-gone", Auditing, Secret), host.Identifier, Token);
        var id = IdFrom(made);
        var shown = await CountAsync(host, $"public.password_reset_link WHERE person_id = {id}");
        using var first = await ResetAsync(host, id);
        using var deactivated = await host.PostAsync($"/people/{id}/deactivate", "{}", Token);

        using var again = await host.PostFormAsAsync(
            $"/pessoas/{id}/reposicao", new Dictionary<string, string>(StringComparer.Ordinal) { ["emitidos"] = shown.ToString(CultureInfo.InvariantCulture) }, host.Identifier, Token);
        var page = await again.Content.ReadAsStringAsync(Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, deactivated.StatusCode, again.StatusCode));
        Assert.Contains("Pessoa desativada, sem senha a repor.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("a senha já foi reposta depois que a página abriu", page, StringComparison.Ordinal);
        Assert.Equal(1L, await CountAsync(host, $"public.password_reset_link WHERE person_id = {id}"));
    }

    /// <summary>The form of the registration of a person, by the names the screen gives its fields.</summary>
    private static Dictionary<string, string> Person(string name, string function, string password) =>
        new(StringComparer.Ordinal) { ["nome"] = name, ["função"] = function, ["senha"] = password };

    private static Dictionary<string, string> NoFields => new(StringComparer.Ordinal);

    /// <summary>
    /// The reset of the password of the person by the form of their page, which carries the number of links issued when it was shown: with no e-mail declared, the answer carries the
    /// link to hand over.
    /// </summary>
    private static async Task<HttpResponseMessage> ResetAsync(AuthenticatedHost host, long id)
    {
        var seen = await CountAsync(host, $"public.password_reset_link WHERE person_id = {id}");
        return await host.PostFormAsAsync(
            $"/pessoas/{id}/reposicao", new Dictionary<string, string>(StringComparer.Ordinal) { ["emitidos"] = seen.ToString(CultureInfo.InvariantCulture) }, host.Identifier, Token);
    }

    /// <summary>The person opens nothing but the form of the link the answer of the reset carries, with no session, and defines the password.</summary>
    private static async Task<HttpResponseMessage> DefineAsync(AuthenticatedHost host, HttpResponseMessage reset, string password)
    {
        var page = WebUtility.HtmlDecode(await reset.Content.ReadAsStringAsync(Token));
        // The link leads to the address the installation declares, never to the host the request reached.
        var code = Regex.Match(page, "https://cdg\\.example/senha/definir\\?codigo=(?<code>[A-Za-z0-9_-]+)", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups["code"].Value;
        Assert.NotEmpty(code);
        return await host.PostFormAsAsync(
            "/senha/definir", new Dictionary<string, string>(StringComparer.Ordinal) { ["codigo"] = code, ["senha-nova"] = password, ["senha-repetida"] = password }, session: null, Token);
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    /// <summary>The identifier the registration gave, which the answer leaves in the notice the list of the people shows next.</summary>
    private static long IdFrom(HttpResponseMessage made)
    {
        var line = Assert.Single(made.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith(Registered, StringComparison.Ordinal));
        return long.Parse(line[Registered.Length..line.IndexOf(';', StringComparison.Ordinal)], CultureInfo.InvariantCulture);
    }

    /// <summary>The fields the form marks as refused, by the identifier of their error.</summary>
    private static string[] FieldsInError(string page) =>
        [.. Regex.Matches(page, "id=\"(?<field>[^\"]+)-erro\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(match => match.Groups["field"].Value)];

    /// <summary>The form of the change of the own password, from the password the administration set to the person's own.</summary>
    private static Dictionary<string, string> OwnChange => new(StringComparer.Ordinal) { ["senha-atual"] = Secret, ["senha-nova"] = Own, ["senha-repetida"] = Own };

    /// <summary>The session of a person the administration registered, who entered with the password it set and changed it, as the entry asks first.</summary>
    private static async Task<string?> EnterChangedAsync(AuthenticatedHost host, string name)
    {
        var session = await host.EnterAsync(name, Secret, Token);
        using var changed = await host.PostFormAsAsync("/minha-conta/senha", OwnChange, session, Token);
        Assert.Equal(HttpStatusCode.SeeOther, changed.StatusCode);
        return session;
    }

    private static async Task<long> IdOfAsync(AuthenticatedHost host, string name) =>
        (long)(await ScalarAsync(host, $"SELECT id FROM public.person WHERE name = '{name}'"))!;

    private static async Task<long> CreatedBySystemAsync(AuthenticatedHost host, string name)
    {
        await using var source = NpgsqlDataSource.Create(host.ApplicationConnectionString);
        var made = await new PersonRegistry(source).CreateAsync(new NewPerson(name, Auditing), CustodyAuthor.System, Token);
        return made.PersonId!.Value;
    }

    private static Task<long> EventsAsync(AuthenticatedHost host, string step, long item, long author) =>
        CountAsync(host, $"public.custody_event WHERE step = '{step}' AND item_kind = 'person' AND item_id = {item} AND actor_person_id = {author}");

    private static async Task<long> CountAsync(AuthenticatedHost host, string from) =>
        (long)(await ScalarAsync(host, $"SELECT count(*) FROM {from}"))!;

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the tests, never input.")]
    private static async Task<object?> ScalarAsync(AuthenticatedHost host, string statement)
    {
        await using var connection = await Sql.OpenAsync(host.OwnerConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
