using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The page that defines the password by the link of a reset (issue 600), open, in process, over a migrated database of its own: a link that counts shows the form with the code in the body;
/// a code used, expired, replaced by a newer one or made up gets one same answer, for the page and for the form; the definition spends the link and takes the browser on without the code;
/// and the code is in no line of the log, no event of the chain and no row of the database.
/// </summary>
[Trait("Category", "Database")]
public sealed class PasswordDefineRouteTests
{
    private const string Chosen = "zqx a password only the person knows";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ALinkThatCountsShowsTheFormWithTheCodeInTheBody()
    {
        await using var world = await World.StartAsync();
        var code = await world.IssueAsync(await world.NewPersonAsync(), TimeProvider.System);

        using var response = await world.Host.GetAsync($"{ScreenPaths.LinkDefine}?codigo={code}", identifier: null, encrypted: true, Token);
        var page = await response.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"type=\"hidden\" name=\"{PasswordDefineScreen.CodeKey}\" value=\"{code}\"", page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{ScreenPaths.LinkDefine}\"", page, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"new-password\"", page, StringComparison.Ordinal);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [DatabaseFact]
    public async Task UsedExpiredOrSupersededLinkGetsTheUniformRefusal()
    {
        await using var world = await World.StartAsync();
        var used = await world.IssueAsync(await world.NewPersonAsync(), TimeProvider.System);
        Assert.Equal(PersonOutcome.Done, (await world.Links.DefineAsync(used, Chosen, Token)).Outcome);
        var expired = await world.IssueAsync(await world.NewPersonAsync(), new FakeTimeProvider(DateTimeOffset.UtcNow.AddHours(-2)));
        var twice = await world.NewPersonAsync();
        var superseded = await world.IssueAsync(twice, TimeProvider.System);
        var newest = await world.IssueAsync(twice, TimeProvider.System);
        var madeUp = new string('A', 43);

        var reference = await world.RefusalAsync(madeUp);
        Assert.Equal(await world.MissingPageAsync(), reference.PageBody);
        foreach (var code in new[] { used, expired, superseded, madeUp })
        {
            Assert.Equal(reference, await world.RefusalAsync(code));
        }

        Assert.True(await world.Links.CountsAsync(newest, Token));
        Assert.NotEqual(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(twice, Chosen, Token));
    }

    [DatabaseFact]
    public async Task TheLinkDefinesThePasswordOnceAndTheBrowserGoesOnWithoutTheCode()
    {
        await using var world = await World.StartAsync();
        var person = await world.NewPersonAsync();
        var code = await world.IssueAsync(person, TimeProvider.System);

        using var defined = await world.PostAsync(code, Chosen, Chosen);
        using var after = await world.Host.GetAsync(defined.Headers.Location!.OriginalString, identifier: null, encrypted: true, Token);

        Assert.Equal((HttpStatusCode.SeeOther, "/senha/definir?definida"), (defined.StatusCode, defined.Headers.Location.OriginalString));
        Assert.Contains("Senha definida, e o link deixou de valer.", await after.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(person, Chosen, Token));
        Assert.False(await world.Links.CountsAsync(code, Token));
    }

    [DatabaseFact]
    public async Task AnEmptyWeakOrMismatchedPasswordIsRefusedAtTheFieldAndTheLinkStillCounts()
    {
        await using var world = await World.StartAsync();
        var code = await world.IssueAsync(await world.NewPersonAsync(), TimeProvider.System);

        foreach (var (password, repeated, said) in new[]
        {
            (string.Empty, string.Empty, "Informe a nova senha."),
            ("zqx-curta", "zqx-curta", "A nova senha precisa ter pelo menos 15 caracteres"),
            (Chosen, Chosen + "!", "As duas senhas novas não são iguais."),
        })
        {
            using var refused = await world.PostAsync(code, password, repeated);
            var page = WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(Token));

            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains(said, page, StringComparison.Ordinal);
            Assert.Contains($"value=\"{code}\"", page, StringComparison.Ordinal);
        }

        Assert.True(await world.Links.CountsAsync(code, Token));
    }

    [DatabaseFact]
    public async Task SecretIsInNoLogNorEvent()
    {
        await using var world = await World.StartAsync();
        var code = await world.IssueAsync(await world.NewPersonAsync(), TimeProvider.System);

        using var shown = await world.Host.GetAsync($"{ScreenPaths.LinkDefine}?codigo={code}", identifier: null, encrypted: true, Token);
        using var defined = await world.PostAsync(code, Chosen, Chosen);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (shown.StatusCode, defined.StatusCode));
        Assert.All(world.Log.Lines, line =>
        {
            Assert.DoesNotContain(code, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Chosen, line, StringComparison.Ordinal);
        });
        var rows = await world.Database.FirstColumnAsOwnerAsync(
            "SELECT row_to_json(e)::text FROM public.custody_event e UNION ALL SELECT row_to_json(l)::text FROM public.password_reset_link l");
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.DoesNotContain(code, row, StringComparison.Ordinal));
    }

    private sealed class World : IAsyncDisposable
    {
        private readonly NpgsqlDataSource source;

        private World(ScratchDatabase database, NpgsqlDataSource source, SessionedHost host, RecordedLog log)
        {
            Database = database;
            this.source = source;
            Host = host;
            Log = log;
            Credentials = new PersonCredentials(source, new PasswordDerivation(1));
            Links = LinksOf(source, TimeProvider.System);
        }

        internal ScratchDatabase Database { get; }

        internal SessionedHost Host { get; }

        internal RecordedLog Log { get; }

        internal PersonCredentials Credentials { get; }

        internal PasswordResetLinks Links { get; }

        internal static async Task<World> StartAsync()
        {
            var database = await ScratchDatabase.MigratedAsync();
            var source = NpgsqlDataSource.Create(database.AppConnectionString);
            var log = new RecordedLog();
            var host = await SessionedHost.StartAsync(
                services => services.AddSingleton<ILoggerProvider>(log).AddSingleton(_ => NpgsqlDataSource.Create(database.AppConnectionString))
                    .AddSingleton(provider => LinksOf(provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System)),
                routes =>
                {
                    ScreenGate.Use((IApplicationBuilder)routes);
                    PasswordDefineEndpoint.Map(routes);
                },
                Token);
            return new World(database, source, host, log);
        }

        /// <summary>An active person, who issues the link for themselves.</summary>
        internal async Task<long> NewPersonAsync()
        {
            var made = await new PersonRegistry(source).CreateAsync(new NewPerson($"zqx-pessoa-{Guid.NewGuid():N}", PersonFunctions.Administration), CustodyAuthor.System, Token);
            Assert.Equal(PersonOutcome.Done, made.Outcome);
            return made.PersonId!.Value;
        }

        /// <summary>Issues a link for the person on the clock given, and answers its code.</summary>
        internal async Task<string> IssueAsync(long person, TimeProvider time)
        {
            var issued = await LinksOf(source, time).IssueAsync(new LinkRequest(person, person, SessionsEnded: 0, LinkVia.Manual), Token);
            Assert.Equal(PersonOutcome.Done, issued.Result.Outcome);
            return issued.Code!;
        }

        /// <summary>What the page and the form answer to the code: the status and the body of each.</summary>
        internal async Task<(HttpStatusCode Page, string PageBody, HttpStatusCode Form, string FormBody)> RefusalAsync(string code)
        {
            using var page = await Host.GetAsync($"{ScreenPaths.LinkDefine}?codigo={code}", identifier: null, encrypted: true, Token);
            using var form = await PostAsync(code, Chosen, Chosen);
            Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
            return (page.StatusCode, await page.Content.ReadAsStringAsync(Token), form.StatusCode, await form.Content.ReadAsStringAsync(Token));
        }

        /// <summary>The body of the page of an address that leads nowhere, asked for by a browser with no session.</summary>
        internal async Task<string> MissingPageAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/zqx-nao-existe-6000", UriKind.Relative));
            request.Headers.Accept.ParseAdd("text/html");
            using var missing = await Host.SendAsync(request, identifier: null, encrypted: true, Token);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            return await missing.Content.ReadAsStringAsync(Token);
        }

        internal Task<HttpResponseMessage> PostAsync(string code, string password, string repeated)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.LinkDefine, UriKind.Relative))
            {
                Content = new FormUrlEncodedContent(
                [
                    KeyValuePair.Create(PasswordDefineScreen.CodeKey, code),
                    KeyValuePair.Create(PasswordDefineScreen.ReplacementField, password),
                    KeyValuePair.Create(PasswordDefineScreen.RepeatField, repeated),
                ]),
            };
            request.Headers.Accept.ParseAdd("text/html");
            return Host.SendAsync(request, identifier: null, encrypted: true, Token);
        }

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            await source.DisposeAsync();
            await Database.DisposeAsync();
            Log.Dispose();
        }

        private static PasswordResetLinks LinksOf(NpgsqlDataSource source, TimeProvider time) => new(source, new PasswordDerivation(1), TimeSpan.FromHours(1), time);
    }
}
