using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Core.Host.Tests;

/// <summary>
/// Nothing is reached by omission (policy 006, #814): every route the host maps behind the session declares who reaches it, JSON or page, and the routes of the seal and of the audit log
/// declare the functions their screens ask. The inventory is read from the routes the composition really maps, so a route added later with no declaration fails here.
/// </summary>
public sealed class ScreenAccessDeclarationTests
{
    [Fact]
    public void EveryMappedRouteDeclaresScreenAccess()
    {
        var undeclared = MappedRoutes.Read().Where(route => !route.Open && route.Access is null).Select(route => route.ToString()).Order(StringComparer.Ordinal);

        Assert.Empty(undeclared);
    }

    [Fact]
    public void APersonWhosePasswordAnotherSetReachesTheChangeOfThePasswordAndTheExitAlone()
    {
        var beforeChange = MappedRoutes.Read().Where(route => route.Access?.AnswersBeforeChange == true).Select(route => route.ToString()).Order(StringComparer.Ordinal);

        Assert.Equal(["DELETE /session", "GET /minha-conta/senha", "POST /minha-conta/senha", "POST /saida"], beforeChange);
    }

    [Fact]
    public async Task SealRoutesRequireAdministration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(ScreenPaths.Seal, StringComparison.Ordinal)).ToList();
        await using var host = await StartAsync(SealScreensEndpoint.Map, cancellationToken);
        var identifier = host.SeedSession();

        using var issue = await host.PostAsync(ScreenPaths.SealIssue, "{}", identifier, cancellationToken);
        using var confirmation = await host.PostAsync(ScreenPaths.SealConfirm, JsonSerializer.Serialize(new { seal = "x" }), identifier, cancellationToken);

        Assert.Equal(3, declared.Count);
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Administration], FunctionsOf(route)));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (issue.StatusCode, confirmation.StatusCode));
    }

    [Fact]
    public async Task AdministrationNoLongerReadsTheServerLog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = Assert.Single(MappedRoutes.Read(), route => route.Pattern == AuditEndpoint.Route);
        await using var host = await StartAsync(AuditEndpoint.Map, cancellationToken);

        using var listing = await host.GetAsync(AuditEndpoint.Route, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal([PersonFunctions.Audit], FunctionsOf(declared));
        Assert.Equal(HttpStatusCode.NotFound, listing.StatusCode);
    }

    [Fact]
    public async Task ServerLogScreenRequiresAudit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = Assert.Single(MappedRoutes.Read(), route => route.Pattern == ScreenPaths.ServerLog);
        await using var host = await StartAsync(ServerLogScreensEndpoint.Map, cancellationToken);

        using var screen = await host.GetAsync(ScreenPaths.ServerLog, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal([PersonFunctions.Audit], FunctionsOf(declared));
        Assert.Equal((ServerLogScreen.Title, 92), (declared.Access?.Caption, declared.Access?.Place ?? 0));
        Assert.Equal(HttpStatusCode.NotFound, screen.StatusCode);
    }

    [Fact]
    public void TaxonomyScreenIsForTheFourFunctionsWithADomainAtPlace28()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern == ScreenPaths.Codebook).ToList();

        Assert.Equal(2, declared.Count);
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Annotation, "Arbitragem", "Avaliação", PersonFunctions.Curation], FunctionsOf(route)));
        Assert.Equal((CodebookScreen.Title, 28), Assert.Single(declared, route => route.Access?.Caption is not null).Access is { } access ? (access.Caption, access.Place) : default);
    }

    [Fact]
    public void CriterionScreenRequiresCurationOnly()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern == ScreenPaths.Criteria).ToList();

        Assert.Equal(2, declared.Count);
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Curation], FunctionsOf(route)));
        Assert.Equal((CriterionScreen.Title, 29), Assert.Single(declared, route => route.Access?.Caption is not null).Access is { } access ? (access.Caption, access.Place) : default);
    }

    [Fact]
    public void EntryScreenRequiresCurationOnly()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern == ScreenPaths.Glossary).ToList();

        Assert.Equal(2, declared.Count);
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Curation], FunctionsOf(route)));
        Assert.All(declared, route => Assert.Null(route.Access?.Caption));
    }

    [Fact]
    public void ReportScreensRequireCurationOnly()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(ScreenPaths.Reports, StringComparison.Ordinal)).ToList();

        Assert.Equal(7, declared.Count);
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Curation], FunctionsOf(route)));
        Assert.Equal(("Relatos", 31), Assert.Single(declared, route => route.Access?.Caption is not null).Access is { } access ? (access.Caption, access.Place) : default);
    }

    [Fact]
    public void ExportScreensRequireCurationOnlyAndOnlyTheListIsInTheMenu()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(ScreenPaths.Releases, StringComparison.Ordinal)).ToList();

        Assert.Equal(
            [
                "GET /exportacoes", "GET /exportacoes/adulteracao", "GET /exportacoes/nova", "GET /exportacoes/{id:long}", "GET /exportacoes/{id:long}/aprovacao", "GET /exportacoes/{id:long}/aprovar", "GET /exportacoes/{id:long}/entrega", "GET /exportacoes/{id:long}/historico", "GET /exportacoes/{id:long}/liberar/{finding:long}", "GET /exportacoes/{id:long}/recusar",
                "POST /exportacoes/adulteracao", "POST /exportacoes/nova", "POST /exportacoes/{id:long}/aprovar", "POST /exportacoes/{id:long}/liberar/{finding:long}", "POST /exportacoes/{id:long}/produzir", "POST /exportacoes/{id:long}/recusar", "POST /exportacoes/{id:long}/retirar"
            ],
            declared.Select(route => route.ToString()).Order(StringComparer.Ordinal));
        Assert.All(declared, route => Assert.Equal([PersonFunctions.Curation], FunctionsOf(route)));
        Assert.Equal("GET /exportacoes", Assert.Single(declared, route => route.Access?.Caption is not null).ToString());
    }

    // docs/requisitos/029-metrica-sem-texto.md: the service refuses the other functions too, with the same page, so the answer alone does not tell when the gate stops doing it.
    [Fact]
    public void MeasurementScreensRequireEvaluationOnly()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(ScreenPaths.Measurement, StringComparison.Ordinal)).ToList();

        Assert.Equal(["GET /concordancia", "GET /concordancia/{id:long}", "POST /concordancia/medir"], declared.Select(route => route.ToString()).Order(StringComparer.Ordinal));
        Assert.All(declared, route => Assert.Equal(["Avaliação"], FunctionsOf(route)));
    }

    // docs/decisoes/0092-parecer-para-duas-funcoes.md: the curation reads the opinion and does not issue it, and the service refuses the others with the same page, as in the measurement.
    [Fact]
    public void OpinionIsReadByTwoFunctionsAndIssuedByTheEvaluationOnly()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(ScreenPaths.Opinion, StringComparison.Ordinal))
            .Select(route => $"{route}: {string.Join(", ", FunctionsOf(route))}").Order(StringComparer.Ordinal);

        Assert.Equal([$"GET /parecer: Avaliação, {PersonFunctions.Curation}", "POST /parecer/emitir: Avaliação"], declared);
    }

    [Fact]
    public async Task EventsScreenRequiresAuditOnly()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = Assert.Single(MappedRoutes.Read(), route => route.Pattern == ScreenPaths.Events);
        await using var host = await StartAsync(EventsScreensEndpoint.Map, cancellationToken);

        using var screen = await host.GetAsync(ScreenPaths.Events, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal([PersonFunctions.Audit], FunctionsOf(declared));
        Assert.Equal((EventsScreen.Title, 91), (declared.Access?.Caption, declared.Access?.Place ?? 0));
        Assert.Equal(HttpStatusCode.NotFound, screen.StatusCode);
    }

    [Fact]
    public async Task AnalysisRouteRequiresAdministrationBecauseItReadsTheContentOfAText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = Assert.Single(MappedRoutes.Read(), route => route.Pattern == AnalysisEndpoint.Route);
        await using var host = await StartAsync(AnalysisEndpoint.Map, cancellationToken);

        using var refused = await host.PostAsync(AnalysisEndpoint.Route, /*lang=json,strict*/ """{"text":"ZQX-FAKE-NOTHING","language":"pt"}""", host.SeedSession(), cancellationToken);

        Assert.Equal([PersonFunctions.Administration], FunctionsOf(declared));
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Fact]
    public async Task PeopleRoutesRequireAdministrationAndAnswer404NotForbiddenToWhoLacksIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var declared = MappedRoutes.Read().Where(route => route.Pattern.StartsWith(OperatorsEndpoint.Route, StringComparison.Ordinal)).ToList();
        await using var host = await StartAsync(OperatorsEndpoint.Map, cancellationToken);
        var identifier = host.SeedSession();

        using var deactivated = await host.PostAsync($"{OperatorsEndpoint.Route}/1/deactivate", "{}", identifier, cancellationToken);

        var route = Assert.Single(declared);
        Assert.Equal(FunctionsOfScreen(ScreenPaths.Operators), FunctionsOf(route));
        Assert.Equal(HttpStatusCode.NotFound, deactivated.StatusCode);
    }

    private static string[] FunctionsOf(MappedRoute route) => [.. (route.Access?.Functions ?? []).Order(StringComparer.Ordinal)];

    /// <summary>The functions the screen of the path declares: what the route of JSON of the same data has to declare too.</summary>
    private static string[] FunctionsOfScreen(string path) =>
        FunctionsOf(Assert.Single(MappedRoutes.Read(), route => route.Method == HttpMethod.Get.Method && route.Pattern == path));

    private static Task<SessionedHost> StartAsync(Action<IEndpointRouteBuilder> map, CancellationToken cancellationToken) =>
        SessionedHost.StartAsync(
            services => services,
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                map(routes);
            },
            cancellationToken);
}
