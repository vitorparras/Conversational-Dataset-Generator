using System.Net;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.People;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The first person made by the screen (issue 759), in process and over a real database: only with the code of the start, once, and afterwards the address answers as one that does not exist.
/// </summary>
[Trait("Category", "Database")]
public sealed class FirstOperatorPageTests
{
    private const string Missing = "/zqx-nao-existe-7590";
    private const string Html = "text/html";

    [Fact]
    public async Task Ca1AnotherCodeMakesNobodyAndGivesBackTheNameAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        var wrong = $"ZQX{Guid.NewGuid():N}";

        var refused = await CreateAsync(entry, wrong, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(FirstOperatorScreen.WrongCode, refused.Text, StringComparison.Ordinal);
        Assert.Contains($"value=\"{entry.Name}\"", refused.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(wrong, refused.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(entry.Password, refused.Text, StringComparison.Ordinal);
        Assert.Equal(["0"], await PeopleAsync(entry));
    }

    [Fact]
    public async Task Ca3TheCodeMakesTheAdministratorWhoThenEntersAndItsFileIsGone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        var code = await CodeAsync(entry);

        var made = await CreateAsync(entry, $" {string.Concat(code.Select(char.ToLowerInvariant))} ", cancellationToken);
        var entered = await PostAsync(entry, ScreenPaths.SignIn, [(SignInScreen.NameField, entry.Name), (SignInScreen.SecretField, entry.Password)], cancellationToken);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.SignIn), (made.Status, made.Location));
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Home), (entered.Status, entered.Location));
        Assert.Equal([PersonFunctions.Administration], await entry.Database.FirstColumnAsOwnerAsync("SELECT function_name FROM public.person"));
        Assert.False(File.Exists(entry.CodeFile));
    }

    [Fact]
    public async Task Ca3TheCodeIsInNoAddressPageLogNorChain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        var code = await CodeAsync(entry);

        var refused = await CreateAsync(entry, code, cancellationToken, repeated: "zqx-outra");
        var made = await CreateAsync(entry, code, cancellationToken);

        var kept = await entry.Database.FirstColumnAsOwnerAsync("SELECT to_jsonb(e)::text FROM public.custody_event e UNION ALL SELECT to_jsonb(c)::text FROM public.person_change c");
        Assert.NotEmpty(kept);
        Assert.Contains(entry.Log.Lines, line => line.Contains(FirstOperatorCodeFile.Name, StringComparison.Ordinal));
        Assert.DoesNotContain(code, string.Concat([refused.Text, made.Text, made.Location, .. kept, .. entry.Log.Lines]), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ca3ARefusalSpendsNoCode()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);

        var code = await CodeAsync(entry);
        var mismatch = await CreateAsync(entry, code, cancellationToken, repeated: "zqx-outra");
        var blank = await PostAsync(entry, ScreenPaths.FirstOperator, [(FirstOperatorScreen.CodeField, code), (FirstOperatorScreen.NameField, entry.Name)], cancellationToken);
        var made = await CreateAsync(entry, code, cancellationToken);

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.SeeOther], [mismatch.Status, blank.Status, made.Status]);
        Assert.Equal(["1"], await PeopleAsync(entry));
    }

    [Theory]
    [InlineData("GET", true)]
    [InlineData("GET", false)]
    [InlineData("POST", true)]
    [InlineData("POST", false)]
    [InlineData("PUT", false)]
    public async Task Ca2WithSomeoneRegisteredTheAddressAnswersAsOneThatDoesNotExist(string method, bool asPage)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        foreach (var identifier in new[] { null, entry.Host.SeedSession() })
        {
            var closed = await AskAsync(entry, new Asked(method, ScreenPaths.FirstOperator, asPage, identifier), cancellationToken);
            var missing = await AskAsync(entry, new Asked(method, Missing, asPage, identifier), cancellationToken);

            // Without a session both go to the entry, each carrying its own path back (issue 493).
            Assert.Equal(missing with { Location = missing.Location?.Replace(Uri.EscapeDataString(Missing), Uri.EscapeDataString(ScreenPaths.FirstOperator), StringComparison.Ordinal) }, closed);
            Assert.Equal(asPage && identifier is null ? HttpStatusCode.SeeOther : HttpStatusCode.NotFound, closed.Status);
        }
    }

    [Fact]
    public async Task Ca3TheCodeUsedIsWorthNothingEvenIfTheRegistryIsEmptiedWhileTheHostRuns()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        var code = await CodeAsync(entry);
        _ = await CreateAsync(entry, code, cancellationToken);

        await entry.Database.ExecuteAsSuperuserAsync("SET session_replication_role = replica; DELETE FROM public.person");
        var again = await AskAsync(entry, new Asked("GET", ScreenPaths.FirstOperator, AsPage: false, Identifier: null), cancellationToken);
        _ = await CreateAsync(entry, code, cancellationToken);

        Assert.Equal((HttpStatusCode.NotFound, "0"), (again.Status, Assert.Single(await PeopleAsync(entry))));
    }

    [Fact]
    public async Task Ca3TheOneThatFindsTheChainBusyOnceSomeoneIsRegisteredIsSentToTheEntryAsAnyLateComer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        await entry.Database.RunAsOwnerAsync(
            "CREATE FUNCTION public.zqx_busy() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(7590); RAISE EXCEPTION USING ERRCODE = 'serialization_failure'; END $$",
            "CREATE TRIGGER zqx_busy BEFORE INSERT ON public.person_credential FOR EACH ROW EXECUTE FUNCTION public.zqx_busy()");
        await using var other = new NpgsqlConnection(entry.Database.OwnerConnectionString);
        await other.OpenAsync(cancellationToken);
        await using var winner = await other.BeginTransactionAsync(cancellationToken);
        await using (var held = new NpgsqlCommand("SELECT pg_advisory_xact_lock(7590); INSERT INTO public.person (name, function_name) VALUES ('zqx-vencedora', 'Auditoria')", other, winner))
        {
            _ = await held.ExecuteNonQueryAsync(cancellationToken);
        }

        var losing = CreateAsync(entry, await CodeAsync(entry), cancellationToken);
        await WaitOnALockAsync(entry, cancellationToken);
        await winner.CommitAsync(cancellationToken);
        var lost = await losing;

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.SignIn), (lost.Status, lost.Location));
        Assert.Equal(["1"], await PeopleAsync(entry));
    }

    // The loser has made its person and waits, at its password, on the lock the winner holds until its person is registered.
    private static async Task WaitOnALockAsync(EntryPagesHost entry, CancellationToken cancellationToken)
    {
        await using var watcher = new NpgsqlConnection(entry.Database.SuperuserConnectionString);
        await watcher.OpenAsync(cancellationToken);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", watcher);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await count.ExecuteScalarAsync(cancellationToken))! == 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The loser did not wait for the winner.");
            await Task.Delay(50, cancellationToken);
        }
    }

    /// <summary>The code as whoever administers the server gets it: from the file.</summary>
    private static async Task<string> CodeAsync(EntryPagesHost entry) => (await File.ReadAllTextAsync(entry.CodeFile, TestContext.Current.CancellationToken)).Trim();

    private static Task<IReadOnlyList<string>> PeopleAsync(EntryPagesHost entry) => entry.Database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.person");

    private static Task<Answer> CreateAsync(EntryPagesHost entry, string code, CancellationToken cancellationToken, string? repeated = null) =>
        PostAsync(
            entry,
            ScreenPaths.FirstOperator,
            [
                (FirstOperatorScreen.CodeField, code), (FirstOperatorScreen.NameField, entry.Name),
                (FirstOperatorScreen.SecretField, entry.Password), (FirstOperatorScreen.RepeatField, repeated ?? entry.Password),
            ],
            cancellationToken);

    private static async Task<Answer> PostAsync(EntryPagesHost entry, string route, (string Name, string Value)[] fields, CancellationToken cancellationToken)
    {
        var form = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = new FormUrlEncodedContent(fields.ToDictionary(field => field.Name, field => field.Value)) };
        form.Headers.Accept.ParseAdd(Html);
        using var response = await entry.Host.SendAsync(form, identifier: null, encrypted: true, cancellationToken);
        return await AnswerOfAsync(response, cancellationToken);
    }

    private static async Task<Answer> AskAsync(EntryPagesHost entry, Asked asked, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(new HttpMethod(asked.Method), new Uri(asked.Route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(asked.AsPage ? Html : "application/json");
        request.Content = asked.Method == "GET" ? null : new FormUrlEncodedContent([new("zqx", "1")]);
        using var response = await entry.Host.SendAsync(request, asked.Identifier, encrypted: true, cancellationToken);
        return await AnswerOfAsync(response, cancellationToken);
    }

    private static async Task<Answer> AnswerOfAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        new(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellationToken)));

    private sealed record Asked(string Method, string Route, bool AsPage, string? Identifier);

    private sealed record Answer(HttpStatusCode Status, string? Location, string Text);
}
