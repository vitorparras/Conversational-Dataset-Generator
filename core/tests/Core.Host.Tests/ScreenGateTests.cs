using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Supervision;
using Core.Persistence.People;
using Core.Platform;
using Core.Platform.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests;

/// <summary>
/// The access policy of the screens in process (#594), behind the real session gate and the screen gate, with no database: with no registry there is no function,
/// so a screen of a function is refused. A screen refused, a page of a route that declares no access and a page of a route that does not exist get the same answer,
/// status and body to the byte (CA-2 of #594, CA-5 of #590); the start page of whoever entered with no function and no domain lists nothing and has no menu (CA-1).
/// </summary>
public sealed class ScreenGateTests
{
    private const string OfAudit = "/zqx-auditoria-5940";
    private const string Unmarked = "/zqx-sem-marca-5940";
    private const string UnmarkedJson = "/zqx-json-sem-marca-8140";
    private const string Missing = "/zqx-nao-existe-5940";
    private const string OfPerson = "/zqx-pessoa-1135/{id}";
    private const string BrowserAccept = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";

    /// <summary>The reach of a password another person set comes from the database; the refusal is given that reach directly (escopo na issue #1116).</summary>
    [Fact]
    public async Task ARequestThatDoesNotAskForAPageWithThePasswordExpiredIsAProblemOf403ThatSaysToChangeIt()
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Request.Method = HttpMethods.Get;
        context.Response.Body = new MemoryStream();

        await ScreenGate.RefuseAsync(context, new ScreenReach(PersonFunctions.Audit, DomainGrants.None) { PasswordExpired = true });

        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(
            (StatusCodes.Status403Forbidden, "application/problem+json", 403, PasswordScreen.ExpiredText),
            (context.Response.StatusCode, context.Response.ContentType, body.RootElement.GetProperty("status").GetInt32(), body.RootElement.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task ARefusalForAPasswordExpiredIsWrittenToTheLogWithItsReason()
    {
        using var log = new RecordedLog();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging(logging => logging.AddProvider(log)).BuildServiceProvider() };
        context.Request.Method = HttpMethods.Get;
        context.Response.Body = new MemoryStream();

        await ScreenGate.RefuseAsync(context, new ScreenReach(PersonFunctions.Audit, DomainGrants.None) { PasswordExpired = true });

        Assert.Equal(["Warning: Acesso negado: ChangeRequired, GET sem rota"], Refusals(log));
    }

    [Fact]
    public async Task AScreenRefusedIsWrittenToTheLogWithTheTemplateOfTheRouteNeverThePathAsked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(cancellationToken, log);

        using var refused = await host.GetAsync("/zqx-pessoa-1135/4242", host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(["Warning: Acesso negado: NotReached, GET /zqx-pessoa-1135/{id}"], Refusals(log));
    }

    [Fact]
    public async Task ARouteWithoutScreenAccessRefusedIsWrittenToTheLogAsSuch()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(cancellationToken, log);

        using var refused = await host.SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(UnmarkedJson, UriKind.Relative)), host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal([$"Warning: Acesso negado: NoAccessDeclared, POST {UnmarkedJson}"], Refusals(log));
    }

    [Fact]
    public async Task APageOfARouteThatDoesNotExistIsWrittenToTheLogWithoutThePathAsked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(cancellationToken, log);

        using var missing = await host.SendAsync(Page(Missing), host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal(["Warning: Acesso negado: NoRoute, GET sem rota"], Refusals(log));
    }

    [Fact]
    public async Task AScreenReachedWritesNoRefusal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(cancellationToken, log);

        using var start = await host.SendAsync(Page(ScreenPaths.Home), host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Empty(Refusals(log));
    }

    [Fact]
    public async Task AnAnonymousRequestTheSessionGateRefusesWritesNoRefusalOfAccess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(cancellationToken, log);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(UnmarkedJson, UriKind.Relative));

        using var refused = await host.SendAsync(request, identifier: null, encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Empty(Refusals(log));
    }

    [Fact]
    public async Task TheDetailOfTheStatusRefusedIsWrittenToTheLogAsNotReached()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await SessionedHost.StartAsync(
            services => services.AddSingleton<ILoggerProvider>(log).AddSingleton(new StartupReport([], DateTimeOffset.UnixEpoch)).AddSingleton(new ServiceProcessWatch())
                .AddSingleton(new Installation(InstallationKind.Real)).AddSingleton<AuditComparisonState>().AddSingleton<SealWarningState>(),
            routes => StatusEndpoint.Map(routes, RecognizerKind.Http),
            cancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(StatusEndpoint.Route, UriKind.Relative));
        using var refused = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal([$"Warning: Acesso negado: NotReached, GET {StatusEndpoint.Route}"], Refusals(log));
    }

    [Theory]
    [InlineData(OfAudit)]
    [InlineData(Unmarked)]
    public async Task APageRefusedIsAnsweredAsARouteThatDoesNotExistToTheByte(string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartAsync(cancellationToken);
        var identifier = host.SeedSession();

        using var refused = await host.SendAsync(Page(route), identifier, encrypted: true, cancellationToken);
        using var missing = await host.SendAsync(Page(Missing), identifier, encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (refused.StatusCode, missing.StatusCode));
        Assert.Equal(await missing.Content.ReadAsByteArrayAsync(cancellationToken), await refused.Content.ReadAsByteArrayAsync(cancellationToken));
        Assert.Contains(NotFoundScreen.Title, WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync(cancellationToken)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARequestThatDoesNotAskForHtmlToAScreenRefusedIsA404WithNoBodyAsARouteThatDoesNotExist()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartAsync(cancellationToken);
        var identifier = host.SeedSession();

        using var refused = await host.GetAsync(OfAudit, identifier, encrypted: true, cancellationToken);
        using var missing = await host.GetAsync(Missing, identifier, encrypted: true, cancellationToken);

        Assert.Equal(
            [(HttpStatusCode.NotFound, 0L), (HttpStatusCode.NotFound, 0L)],
            [(refused.StatusCode, (await refused.Content.ReadAsByteArrayAsync(cancellationToken)).LongLength),
             (missing.StatusCode, (await missing.Content.ReadAsByteArrayAsync(cancellationToken)).LongLength)]);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task RouteWithoutScreenAccessIsRefused(string method)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartAsync(cancellationToken);
        var identifier = host.SeedSession();

        using var refused = await host.SendAsync(new HttpRequestMessage(new HttpMethod(method), new Uri(UnmarkedJson, UriKind.Relative)), identifier, encrypted: true, cancellationToken);
        using var missing = await host.GetAsync(Missing, identifier, encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (refused.StatusCode, missing.StatusCode));
        Assert.Equal(await missing.Content.ReadAsByteArrayAsync(cancellationToken), await refused.Content.ReadAsByteArrayAsync(cancellationToken));
    }

    [Fact]
    public async Task TheStartOfWhoeverHasNoFunctionAndNoDomainListsNothingWithNoMenuAndNoSelectorAndNoError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartAsync(cancellationToken);
        var identifier = host.SeedSession();

        using var start = await host.SendAsync(Page(ScreenPaths.Home), identifier, encrypted: true, cancellationToken);
        var page = await start.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Contains("class=\"empty-state\"", page, StringComparison.Ordinal);
        Assert.Contains("Nenhum domínio concedido a você", WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        Assert.DoesNotContain("<nav", page, StringComparison.Ordinal);
        Assert.DoesNotContain(DomainPicker.Field, page, StringComparison.Ordinal);
    }

    private static HttpRequestMessage Page(string route)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(BrowserAccept);
        return request;
    }

    private static string[] Refusals(RecordedLog log) => [.. log.Lines.Where(line => line.Contains("Acesso negado", StringComparison.Ordinal))];

    private static Task<SessionedHost> StartAsync(CancellationToken cancellationToken, ILoggerProvider? log = null) =>
        SessionedHost.StartAsync(
            services => log is null ? services : services.AddSingleton(log),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                _ = routes.MapGet(ScreenPaths.Home, Start).WithMetadata(ScreenAccess.Everyone);
                _ = routes.MapGet(OfAudit, Start).WithMetadata(ScreenAccess.Of("Auditoria", 1, PersonFunctions.Audit));
                _ = routes.MapGet(OfPerson, (int id) => id).WithMetadata(ScreenAccess.Of("Auditoria", 1, PersonFunctions.Audit));
                _ = routes.MapGet(Unmarked, Start);
                _ = routes.MapGet(UnmarkedJson, () => Results.Ok(new { reached = true }));
                _ = routes.MapPost(UnmarkedJson, () => Results.Ok(new { reached = true }));
            },
            cancellationToken);

    private static RazorComponentResult<ScreenFrame> Start(HttpContext context) => ScreenResult.Of(context, typeof(HomeScreen), "Início");
}
