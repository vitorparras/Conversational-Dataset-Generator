using System.Net;
using System.Text;
using System.Text.Json;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests;

/// <summary>
/// An error of a route of JSON is a problem of RFC 9457 (#1116): the media type application/problem+json, the status of the answer repeated in the body, and what the
/// answer said before, the route of the entry, the field and the reason, kept in it. These are the errors a host with no database reaches.
/// </summary>
public sealed class JsonRouteProblemTests
{
    private const string ProblemMediaType = "application/problem+json";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARequestWithNoSessionIsAProblemOf401WithTheRouteOfTheEntry()
    {
        await using var host = await SessionedHost.StartWithAnalysisAsync(Token);

        using var response = await host.PostAsync(AnalysisEndpoint.Route, /*lang=json,strict*/ """{"text":"zqx","language":"pt","resumes":null}""", identifier: null, Token);

        var problem = await ProblemOfAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal(SessionEndpoint.Route, problem.GetProperty("signIn").GetString());
    }

    [Fact]
    public async Task AnEntryWithNoDatabaseIsAProblemOf503()
    {
        await using var host = await SessionedHost.StartAsync(services => services, SessionEndpoint.Map, Token);

        using var response = await host.PostAsync(SessionEndpoint.Route, /*lang=json,strict*/ """{"name":"zqx","password":"zqx"}""", identifier: null, Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task AnActOverAPersonWithNoDatabaseIsAProblemOf503()
    {
        await using var host = await SessionedHost.StartAsync(services => services, OperatorsEndpoint.Map, Token);

        using var response = await host.PostAsync(OperatorsEndpoint.Route + "/1/deactivate", "{}", host.SeedSession(), Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task TheReadingOfTheChainWithNoDatabaseIsAProblemOf503()
    {
        await using var host = await ChainHostAsync(ChainVerificationEndpoint.Map);

        using var response = await host.GetAsync(ChainVerificationEndpoint.Route, host.SeedSession(), encrypted: true, Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task ATextThatIsNotASealIsAProblemOf400WithTheFieldTheProblemAndTheReason()
    {
        await using var host = await ChainHostAsync(SealVerificationEndpoint.Map);

        using var response = await host.PostAsync(ChainVerificationEndpoint.Route, /*lang=json,strict*/ """{"seal":"zqx"}""", host.SeedSession(), Token);

        var problem = await ProblemOfAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(
            ("seal", "UnknownForm", "O texto não é um selo da forma que esta versão lê."),
            (problem.GetProperty("field").GetString(), problem.GetProperty("problem").GetString(), problem.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task ABodyThatAnnouncesMoreThanTheLimitOfASealIsAProblemOf413()
    {
        await using var host = await ChainHostAsync(routes =>
        {
            SealBodyLimit.Use((IApplicationBuilder)routes);
            SealVerificationEndpoint.Map(routes);
        });

        using var response = await host.PostAsync(ChainVerificationEndpoint.Route, Oversized(), host.SeedSession(), Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.RequestEntityTooLarge);
    }

    /// <summary>On the routes as the host maps them, so the problem also proves where the host puts the one that gives it.</summary>
    [Fact]
    public async Task ABodyOutsideTheShapeOfTheEntryIsAProblemOf400()
    {
        await using var host = await SessionedHost.StartAsync(services => services, routes => HostRoutes.Map((WebApplication)routes, RecognizerKind.Fake), Token);

        using var response = await host.PostAsync(SessionEndpoint.Route, /*lang=json,strict*/ """{"name":"zqx"}""", identifier: null, Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ABodyThatAnnouncesNothingAndReadsPastTheLimitOfASealIsAProblemOf413()
    {
        await using var host = await ChainHostAsync(routes =>
        {
            SealBodyLimit.Use((IApplicationBuilder)routes);
            ProblemBody.Use((IApplicationBuilder)routes);
            SealVerificationEndpoint.Map(routes);
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ChainVerificationEndpoint.Route, UriKind.Relative))
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(Oversized()))),
        };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.TransferEncodingChunked = true;

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, Token);

        _ = await ProblemOfAsync(response, HttpStatusCode.RequestEntityTooLarge);
    }

    /// <summary>The host answers no 405: a method the route does not take reaches the gate as a route nobody reaches.</summary>
    [Fact]
    public async Task AMethodTheRouteDoesNotTakeIsThe404WithNoBodyOfARouteThatDoesNotExist()
    {
        await using var host = await SessionedHost.StartAsync(services => services, routes => HostRoutes.Map((WebApplication)routes, RecognizerKind.Fake), Token);
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(SessionEndpoint.Route, UriKind.Relative));

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(
            (HttpStatusCode.NotFound, null, string.Empty),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task TheScreenThatConfirmsASealKeepsItsBare413()
    {
        await using var host = await ChainHostAsync(routes =>
        {
            SealBodyLimit.Use((IApplicationBuilder)routes);
            ProblemBody.Use((IApplicationBuilder)routes);
            SealScreensEndpoint.Map(routes);
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.SealConfirm, UriKind.Relative))
        {
            Content = new StringContent("selo=" + new string('z', (int)SealBodyLimit.Bytes), Encoding.UTF8, "application/x-www-form-urlencoded"),
        };

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(
            (HttpStatusCode.RequestEntityTooLarge, null, string.Empty),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task AScreenThatAnswersAnErrorWithNoBodyKeepsItWithNoProblem()
    {
        const string Screen = "/zqx-tela-1116";
        await using var host = await SessionedHost.StartAsync(
            services => services,
            routes =>
            {
                ProblemBody.Use((IApplicationBuilder)routes);
                _ = routes.MapPost(Screen, () => Results.StatusCode(StatusCodes.Status415UnsupportedMediaType)).WithMetadata(ScreenAccess.Everyone);
            },
            Token);

        using var response = await host.PostAsync(Screen, "{}", host.SeedSession(), Token);

        Assert.Equal(
            (HttpStatusCode.UnsupportedMediaType, null, string.Empty),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>
    /// Checks the answer is a problem of the status with no identifier of the request, which would tell apart refusals meant to read the same, and returns its body,
    /// where the test reads what it carries besides.
    /// </summary>
    internal static async Task<JsonElement> ProblemOfAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(
            (status, ProblemMediaType, (int)status, false),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, body.RootElement.GetProperty("status").GetInt32(), body.RootElement.TryGetProperty("traceId", out _)));
        return body.RootElement.Clone();
    }

    private static string Oversized() => JsonSerializer.Serialize(new SealAsked(new StringBuilder().Append('z', (int)SealBodyLimit.Bytes).ToString()));

    /// <summary>The host of the routes of the chain with no database: the verification has nothing to read.</summary>
    private static Task<SessionedHost> ChainHostAsync(Action<IEndpointRouteBuilder> routes) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton(provider => new ChainVerificationService(null, new VerificationSchedule(TimeSpan.FromHours(1)), TimeProvider.System, provider.GetRequiredService<ILoggerFactory>()))
                .AddSingleton(new SealDeclaration(SealSituation.External, null)),
            routes,
            Token);
}
