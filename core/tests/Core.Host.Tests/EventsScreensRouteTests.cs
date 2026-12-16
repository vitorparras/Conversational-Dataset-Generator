using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the events of access behind the real gates, over the world of two domains with one item in the first: the audit filters the chain by person, domain and
/// period with the page cut by the server (CA-1), the refusals of one person come together (CA-2), no line carries content nor an identity (CA-3), and only the audit reaches it (CA-4).
/// </summary>
[Trait("Category", "Database")]
public sealed partial class EventsScreensRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Missing = "/zqx-nao-existe-6310";
    private const string Marker = "PESSOA_00000012";
    private const string Reading = "Leu o texto pseudonimizado do item 1";
    private const string RouteRefused = "zqx-rota-recusada";
    private const string OldRoute = "zqx-rota-antiga";
    private const string Granted = "Concedeu o domínio a zqx-curator-b";

    private const string Read =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT p.id, false, 'item_text', 1, 'pseudonymized_text_read', 'content_read', 'concessao/' || g.id FROM public.person p "
        + "JOIN public.domain_grant g ON g.person_id = p.id AND g.domain_id = 1 AND g.revoked_at IS NULL WHERE p.name = 'zqx-annotator'";

    private const string Refused =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', 'zqx-rota-recusada' FROM public.person WHERE name = 'zqx-annotator'";

    private const string ReversalRefused =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + $"SELECT id, false, 'item_text', 1, 'reversal_request_refused', 'reversal_function', '{Marker}' FROM public.person WHERE name = 'zqx-annotator'";

    private const string GrantOfTheSecond =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT NULL, true, 'domain_grant', g.id, 'domain_granted', 'administrative_act', g.term_reference FROM public.domain_grant g "
        + "JOIN public.person p ON p.id = g.person_id WHERE p.name = 'zqx-curator-b' AND g.domain_id = 2";

    private const string Old =
        "INSERT INTO public.custody_event (occurred_at, actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT now() - interval '40 days', id, false, 'person', id, 'access_refused', 'no_access_declared', 'zqx-rota-antiga' FROM public.person WHERE name = 'zqx-curator'";

    private const string NotADay = "Escreva a data como dia, mês e ano.";
    private const string StartErrorId = "id=\"eventos-de-erro\"";
    private const string EndErrorId = "id=\"eventos-ate-erro\"";
    private const string StartError = StartErrorId + " class=\"field__error\" role=\"alert\">";
    private const string EndError = EndErrorId + " class=\"field__error\" role=\"alert\">";

    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly string FortyOneDaysAgo = DateTime.UtcNow.AddDays(-41).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly string ThirtyNineDaysAgo = DateTime.UtcNow.AddDays(-39).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EventsFilterByPersonDomainAndPeriodAndPageOnTheServer()
    {
        await using var world = await WorldAsync();
        await using var host = await StartAsync(world);

        var all = await PageAsync(host, ScreenPaths.Events, world.Auditor);
        var ofTheAnnotator = await PageAsync(host, $"{ScreenPaths.Events}?pessoa=zqx-annotator", world.Auditor);
        var ofTheSecond = await PageAsync(host, $"{ScreenPaths.Events}?dominio=zqx-domain-b", world.Auditor);
        var ofTheFirst = await PageAsync(host, $"{ScreenPaths.Events}?dominio=zqx-domain-a", world.Auditor);
        var longAgo = await PageAsync(host, $"{ScreenPaths.Events}?de={FortyOneDaysAgo}&ate={Today}", world.Auditor);
        var thenOnly = await PageAsync(host, $"{ScreenPaths.Events}?de={FortyOneDaysAgo}&ate={ThirtyNineDaysAgo}", world.Auditor);
        var none = await PageAsync(host, $"{ScreenPaths.Events}?pessoa=zqx-ninguem", world.Auditor);

        Assert.All(new[] { Reading, RouteRefused, Granted }, line => Assert.Contains(line, all, StringComparison.Ordinal));
        Assert.DoesNotContain(OldRoute, all, StringComparison.Ordinal);
        Assert.Contains(Reading, ofTheAnnotator, StringComparison.Ordinal);
        Assert.DoesNotContain(Granted, ofTheAnnotator, StringComparison.Ordinal);
        Assert.Contains(Granted, ofTheSecond, StringComparison.Ordinal);
        Assert.Contains("zqx-curator-b", ofTheSecond, StringComparison.Ordinal);
        Assert.DoesNotContain(Reading, ofTheSecond, StringComparison.Ordinal);
        Assert.Contains(Reading, ofTheFirst, StringComparison.Ordinal);
        Assert.DoesNotContain(Granted, ofTheFirst, StringComparison.Ordinal);
        Assert.Contains(OldRoute, longAgo, StringComparison.Ordinal);
        Assert.Contains(OldRoute, thenOnly, StringComparison.Ordinal);
        Assert.Equal(1, Lines().Count(thenOnly));
        Assert.Contains("Nenhum evento no intervalo", none, StringComparison.Ordinal);

        await world.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', 'zqx-rota-em-serie' FROM public.person, generate_series(1, 55) WHERE name = 'zqx-auditor'");
        var first = await PageAsync(host, ScreenPaths.Events, world.Auditor);
        var second = await PageAsync(host, $"{ScreenPaths.Events}?pagina=2", world.Auditor);

        Assert.Equal(EventsScreen.Size, Lines().Count(first));
        Assert.Contains("zqx-rota-em-serie", first, StringComparison.Ordinal);
        Assert.DoesNotContain(Reading, first, StringComparison.Ordinal);
        Assert.Contains("pagina=2", first, StringComparison.Ordinal);
        Assert.Equal(4 + 55 - EventsScreen.Size, Lines().Count(second));
        Assert.Contains(Reading, second, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RefusalSeriesOfAPersonIsShownTogether()
    {
        await using var world = await WorldAsync();
        await using var host = await StartAsync(world);
        await world.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT id, false, 'item_text', 1, 'item_emptying_refused', 'author_without_function', 'zqx-motivo' FROM public.person WHERE name = 'zqx-annotator'",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + "SELECT id, false, 'reversal_request', 1, 'reversal_authorization_refused', 'reversal_function' FROM public.person WHERE name = 'zqx-annotator'",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + "SELECT id, false, 'reversal_authorization', 1, 'reversal_denied', 'reversal_expired' FROM public.person WHERE name = 'zqx-annotator'",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + "SELECT id, false, 'domain', 2, 'glossary_example_refused', 'administrative_act' FROM public.person WHERE name = 'zqx-annotator'");

        var series = await PageAsync(host, $"{ScreenPaths.Events}?pessoa=zqx-annotator&recusas=sim", world.Auditor);
        var ofTheSecond = await PageAsync(host, $"{ScreenPaths.Events}?dominio=zqx-domain-b&recusas=sim", world.Auditor);

        Assert.Contains("Recusas de zqx-annotator", series, StringComparison.Ordinal);
        Assert.Equal(6, Lines().Count(series));
        Assert.Contains("Recusado: Exemplo ocorre no material (Verbete do glossário)", ofTheSecond, StringComparison.Ordinal);
        Assert.Contains(">Verbete do glossário</td>", series, StringComparison.Ordinal);
        Assert.Contains("Exemplo ocorre no material", series, StringComparison.Ordinal);
        Assert.Contains("Revelação de reversão", series, StringComparison.Ordinal);
        Assert.Contains("Autorização vencida", series, StringComparison.Ordinal);
        Assert.Contains(RouteRefused, series, StringComparison.Ordinal);
        Assert.Contains("Pedido de reversão", series, StringComparison.Ordinal);
        Assert.Contains("Fora da função", series, StringComparison.Ordinal);
        Assert.DoesNotContain(Reading, series, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task NoEventLineCarriesContentNorRevealedIdentity()
    {
        await using var world = await WorldAsync();
        await using var host = await StartAsync(world);

        await world.RunAsOwnerAsync(
            "UPDATE public.domain_grant g SET revoked_at = now() FROM public.person p WHERE p.id = g.person_id AND p.name = 'zqx-annotator' AND g.domain_id = 1",
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + "SELECT id, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/2', function_name FROM public.person WHERE name = 'zqx-annotator'");

        var all = await PageAsync(host, ScreenPaths.Events, world.Auditor);
        var read = await new AccessSeries(world.Source).PageAsync(new AccessFilter(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)), Token);

        Assert.Contains("zqx-termo/1", all, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-termo/2", all, StringComparison.Ordinal);
        Assert.Equal(["zqx-rota-recusada"], read.Select(line => line.Route).OfType<string>());
        Assert.DoesNotContain(Marker, all, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-finalidade", all, StringComparison.Ordinal);
        Assert.DoesNotContain("concessao/", all, StringComparison.Ordinal);
        Assert.DoesNotContain("\x05", all, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EventsRequireAudit()
    {
        await using var world = await WorldAsync();
        await using var host = await StartAsync(world);

        var (missingStatus, missingBody) = await AnswerOfAsync(host, Missing, host.Sessions.Open(world.Curator));
        var (curating, curatingBody) = await AnswerOfAsync(host, ScreenPaths.Events, host.Sessions.Open(world.Curator));
        var (annotating, _) = await AnswerOfAsync(host, ScreenPaths.Events, host.Sessions.Open(world.Annotator));
        var (auditing, _) = await AnswerOfAsync(host, ScreenPaths.Events, host.Sessions.Open(world.Auditor));

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (missingStatus, curating, annotating, auditing));
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(curatingBody));
    }

    [DatabaseFact]
    public async Task FilterLivesInTheAddress()
    {
        await using var world = await WorldAsync();
        await using var host = await StartAsync(world);
        await world.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', 'zqx-rota-em-serie' FROM public.person, generate_series(1, 55) WHERE name = 'zqx-annotator'");

        var page = await PageAsync(host, $"{ScreenPaths.Events}?pessoa=zqx-annotator&dominio=&de={FortyOneDaysAgo}&ate={Today}&recusas=sim", world.Auditor);
        var refused = await PageAsync(host, $"{ScreenPaths.Events}?de=zqx&ate={Today}", world.Auditor);
        var lastDay = await PageAsync(host, $"{ScreenPaths.Events}?de={Today}&ate=9999-12-31", world.Auditor);
        var reversed = await PageAsync(host, $"{ScreenPaths.Events}?de={Today}&ate={FortyOneDaysAgo}", world.Auditor);

        Assert.Contains("value=\"zqx-annotator\"", page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{FortyOneDaysAgo}\"", page, StringComparison.Ordinal);
        Assert.Contains($"pessoa=zqx-annotator&de={FortyOneDaysAgo}&ate={Today}&recusas=sim&pagina=2", page, StringComparison.Ordinal);
        Assert.Equal(
            (true, false, 0),
            (refused.Contains(StartError + NotADay, StringComparison.Ordinal), refused.Contains(EndErrorId, StringComparison.Ordinal), Lines().Count(refused)));
        Assert.Equal(
            (true, false, 0),
            (lastDay.Contains(EndError + NotADay, StringComparison.Ordinal), lastDay.Contains(StartErrorId, StringComparison.Ordinal), Lines().Count(lastDay)));
        Assert.Equal(
            (true, false, 0),
            (reversed.Contains(EndError + "O fim vem antes do início.", StringComparison.Ordinal), reversed.Contains(StartErrorId, StringComparison.Ordinal), Lines().Count(reversed)));
    }

    private static async Task<EmptyingWorld> WorldAsync()
    {
        var world = await EmptyingWorld.CreateAsync();
        await world.RunAsOwnerAsync(Read, Refused, ReversalRefused, GrantOfTheSecond, Old);
        return world;
    }

    private static Task<SessionedHost> StartAsync(EmptyingWorld world) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(world.Source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(world.Source), new PersonCredentials(world.Source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(world.Source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(world.Source))
                .AddSingleton(new AccessSeries(world.Source))
                .AddSingleton(new DomainListing(world.Source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                EventsScreensEndpoint.Map(routes);
            },
            Token);

    private static async Task<string> PageAsync(SessionedHost host, string route, long person)
    {
        var (status, body) = await AnswerOfAsync(host, route, host.Sessions.Open(person));
        Assert.Equal(HttpStatusCode.OK, status);
        return WebUtility.HtmlDecode(System.Text.Encoding.UTF8.GetString(body));
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> AnswerOfAsync(SessionedHost host, string route, string session)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var response = await host.SendAsync(request, session, encrypted: true, Token);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(Token));
    }

    private static string WithoutAddress(byte[] page) => AddressOfTheSelector().Replace(System.Text.Encoding.UTF8.GetString(page), string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex("role=\"rowheader\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Lines();
}
