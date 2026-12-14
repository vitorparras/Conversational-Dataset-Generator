using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The domain of work behind the real gate and the source of grants of production: a person who annotates in one domain and curates in another holds, on each request, the function of the
/// domain the selector chose, and the menu follows it; a domain not granted changes nothing; the choice lives in the session it was made in and in no other session of the same person.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ActiveDomainRouteTests
{
    private const string Annotated = "zqx-dominio-a";
    private const string Curated = "zqx-dominio-b";
    private const string NotGranted = "zqx-dominio-c";
    private const string Person = "zqx-pessoa-dupla";
    private const string BrowserAccept = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PersonWithTwoDomainsHasTheFunctionOfTheActiveOne()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();

        var annotating = await screens.StatusAsync(ScreenPaths.Emptying, session);
        var curating = await screens.StatusAsync($"{ScreenPaths.Emptying}?{DomainPicker.Field}={Curated}", session);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (annotating, curating));
    }

    [DatabaseFact]
    public async Task ScreenActsInTheDomainChosen()
    {
        await using var screens = await ScreensAsync();
        var reach = new ScreenReach(PersonFunctions.Curation, [Annotated, Curated]) { Active = Curated };

        var acting = await screens.ActingAsync(reach);

        Assert.Equal(new ActiveDomain(Curated, screens.CuratedId), acting);
    }

    [DatabaseFact]
    public async Task ActPostedFromThePageOfAnotherDomainIsNotDoneAndSaysTheDomainOfWork()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();
        _ = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);
        var form = await screens.PageAsync($"{ScreenPaths.EmptyingConfirm}?{EmptyingScreen.ItemField}=1", session);

        var (elsewhere, page) = await screens.PostAsync(Annotated, session);
        var (here, _) = await screens.PostAsync(Curated, session);

        Assert.Contains($"id=\"{ActiveDomain.Field}\" name=\"{ActiveDomain.Field}\" value=\"{Curated}\"", form, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, elsewhere);
        Assert.NotEqual(HttpStatusCode.Conflict, here);
        Assert.Matches($"id=\"dominio-mudou\"[^>]*>[^<]*<strong>{Curated}</strong>", page);
    }

    [DatabaseFact]
    public async Task DomainChosenAndThenRevokedEndsTheSessionAndTheNextGoesToTheOneStillGranted()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();
        _ = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);

        await screens.RevokeAsync(Curated);
        var ended = await screens.StatusAsync(ScreenPaths.Emptying, session);
        var next = await screens.StatusAsync(ScreenPaths.Emptying, screens.Open());

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.NotFound), (ended, next));
    }

    [DatabaseFact]
    public async Task MenuFollowsTheFunctionOfTheActiveDomain()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();

        var annotating = await screens.PageAsync(ScreenPaths.Home, session);
        var curating = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);

        Assert.DoesNotContain($"href=\"{ScreenPaths.Emptying}\"", annotating, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.Emptying}\"", curating, StringComparison.Ordinal);
        Assert.Equal((Annotated, Curated), (Selected(annotating), Selected(curating)));
    }

    [DatabaseFact]
    public async Task TheNoticeOfTheDomainChangedComesOnlyWhenTheChoiceChangesTheDomainOfWork()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();

        var same = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Annotated}", session);
        var changed = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);
        var again = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);
        var unchosen = await screens.PageAsync(ScreenPaths.Home, session);

        Assert.Equal((false, true, false, false), (Notified(same), Notified(changed), Notified(again), Notified(unchosen)));
    }

    [DatabaseFact]
    public async Task ChoosingADomainNotGrantedKeepsTheCurrentOne()
    {
        await using var screens = await ScreensAsync();
        var session = screens.Open();
        _ = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", session);

        var page = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={NotGranted}", session);
        var status = await screens.StatusAsync($"{ScreenPaths.Emptying}?{DomainPicker.Field}={NotGranted}", session);

        Assert.Equal((Curated, HttpStatusCode.OK), (Selected(page), status));
        // The page echoes the address typed in the action of its forms; what must not appear is the domain offered as one to choose.
        Assert.DoesNotContain($"<option value=\"{NotGranted}\"", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DomainChosenStaysForThatSessionAlone()
    {
        await using var screens = await ScreensAsync();
        var (chosen, other) = (screens.Open(), screens.Open());
        _ = await screens.PageAsync($"{ScreenPaths.Home}?{DomainPicker.Field}={Curated}", chosen);

        var kept = await screens.StatusAsync(ScreenPaths.Emptying, chosen);
        var untouched = await screens.StatusAsync(ScreenPaths.Emptying, other);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (kept, untouched));
    }

    // The page encodes the accents of the notice, so it is read decoded, as a person reads it.
    private static bool Notified(string page) => WebUtility.HtmlDecode(page).Contains(ScreenFrame.ChosenCaption, StringComparison.Ordinal);

    /// <summary>The domain the selector of the page marks as the one of work; none when the page has no selector or marks nothing.</summary>
    private static string? Selected(string page) => SelectedOption().Match(page) is { Success: true } found ? found.Groups["domain"].Value : null;

    [GeneratedRegex("<option value=\"(?<domain>[^\"]+)\" selected", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedOption();

    [SuppressMessage("Reliability", "CA2000", Justification = "The screens take the database, the source and the host they are given and let go of them with themselves.")]
    private static async Task<Screens> ScreensAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Annotated}'), ('{Curated}'), ('{NotGranted}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Person}', 'Anotação')");
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var person = (await new PersonRegistry(source).IdOfAsync(Person, Token))!.Value;
        await SeededGrants.GrantAsync(database, person, Annotated, "Anotação");
        await SeededGrants.GrantAsync(database, person, Curated, PersonFunctions.Curation);
        var curated = int.Parse((await database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.domain WHERE name = '{Curated}'"))[0], CultureInfo.InvariantCulture);
        var staff = new OperatorAdministration(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(new ServiceCollection().BuildServiceProvider()).AddSingleton(staff).AddSingleton(new BatchRegister(source))
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(ItemEmptyingDesk.On(source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                _ = routes.MapGet(ScreenPaths.Home, (HttpContext context) => ScreenResult.Of(context, typeof(HomeScreen), "Início")).WithMetadata(ScreenAccess.Everyone);
                EmptyingScreensEndpoint.Map(routes);
            },
            Token);
        return new Screens(database, host, source, (person, curated));
    }

    private sealed class Screens(ScratchDatabase database, SessionedHost host, NpgsqlDataSource source, (long Person, int Curated) ids) : IAsyncDisposable
    {
        /// <summary>The identifier the database gave the domain the person curates.</summary>
        internal int CuratedId => ids.Curated;

        internal string Open() => host.Sessions.Open(ids.Person);

        internal Task<ActiveDomain?> ActingAsync(ScreenReach reach)
        {
            var context = new DefaultHttpContext();
            context.Features.Set(reach);
            return ActiveDomain.OfAsync(context, ItemEmptyingDesk.On(source).DomainIdOfAsync);
        }

        internal Task RevokeAsync(string domain) => SeededGrants.RevokeAsync(database, ids.Person, domain);

        /// <summary>The emptying of no item posted from a page of the domain given: the status, and the page answered.</summary>
        internal async Task<(HttpStatusCode Status, string Page)> PostAsync(string pageDomain, string session)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.EmptyingConfirm, UriKind.Relative))
            {
                Content = new FormUrlEncodedContent([new(ActiveDomain.Field, pageDomain), new(EmptyingScreen.ItemField, "0")]),
            };
            request.Headers.Accept.ParseAdd(BrowserAccept);
            using var response = await host.SendAsync(request, session, encrypted: true, Token);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(Token));
        }

        internal async Task<HttpStatusCode> StatusAsync(string path, string session)
        {
            using var response = await host.GetAsync(path, session, encrypted: true, Token);
            return response.StatusCode;
        }

        internal async Task<string> PageAsync(string path, string session)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
            request.Headers.Accept.ParseAdd(BrowserAccept);
            using var response = await host.SendAsync(request, session, encrypted: true, Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsStringAsync(Token);
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await source.DisposeAsync();
            await database.DisposeAsync();
        }
    }
}
