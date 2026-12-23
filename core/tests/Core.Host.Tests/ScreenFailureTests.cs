using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests;

/// <summary>
/// A failure no route handled (#671, CA-4), in process behind the real gates: a request for a page gets 500 on the base page, with the frame and a way back, and nothing
/// of the failure, neither its message nor its kind, and with every header the host asks of the browser; the log names the kind and not the message.
/// Any other request gets 500 with no body and the same headers, and the log names the kind alone as well.
/// </summary>
public sealed class ScreenFailureTests
{
    private const string Failing = "/ZQX-falha-6710";
    private const string Sending = "/ZQX-envio-6710";
    private const string Stalled = "/ZQX-parado-6710";
    private const string Large = "/ZQX-corpo-6710";
    private const string InternalDetail = "ZQX-detalhe-interno-6710";
    private const string BrowserAccept = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";

    [Fact]
    public async Task APageThatFailsIsA500OnTheBasePageWithNothingOfTheFailure()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(log, cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Failing, UriKind.Relative));
        request.Headers.Accept.ParseAdd(BrowserAccept);

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        ResponseHeadersTests.AssertHeaders(response);
        Assert.Contains(FailureScreen.Title, page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.Home}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(InternalDetail, page, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), page, StringComparison.Ordinal);
        Assert.Contains(log.Lines, line => line.Contains(typeof(InvalidOperationException).FullName!, StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains(InternalDetail, StringComparison.Ordinal));
    }

    // The address of a form sent opens no page, so trying again leads to the page that has the form; any other page is tried again at its own address.
    [Theory]
    [InlineData("GET", Failing, HttpStatusCode.InternalServerError, "")]
    [InlineData("POST", Failing, HttpStatusCode.InternalServerError, ScreenPaths.Home)]
    [InlineData("POST", ScreenPaths.OpinionNew, HttpStatusCode.ServiceUnavailable, ScreenPaths.Opinion)]
    [InlineData("POST", ScreenPaths.MeasurementNew, HttpStatusCode.ServiceUnavailable, ScreenPaths.Measurement)]
    public async Task TryingAgainLeadsToAPageThatOpens(string method, string route, HttpStatusCode status, string again)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(
            services => services,
            routes =>
            {
                ScreenFailure.Use((IApplicationBuilder)routes);
                _ = routes.MapGet(Failing, Fail);
                _ = routes.MapPost(Failing, context =>
                {
                    ScreenResult.TryAgainAt(context, ScreenPaths.Home);
                    throw new InvalidOperationException(InternalDetail);
                });
                OpinionScreensEndpoint.Map(routes);
                MeasurementScreensEndpoint.Map(routes);
            },
            cancellationToken);
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(route, UriKind.Relative)) { Content = method == "POST" ? new FormUrlEncodedContent([]) : null };
        request.Headers.Accept.ParseAdd(BrowserAccept);

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal((status, again), (response.StatusCode, FailurePage.AgainOf(await response.Content.ReadAsStringAsync(cancellationToken))));
    }

    [Fact]
    public async Task ARequestThatDoesNotAskForAPageIsA500WithNoBodyAndEveryHeader()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(log, cancellationToken);

        using var response = await host.GetAsync(Failing, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.InternalServerError, 0L), (response.StatusCode, (await response.Content.ReadAsByteArrayAsync(cancellationToken)).LongLength));
        ResponseHeadersTests.AssertHeaders(response);
        Assert.Contains(log.Lines, line => line.Contains(typeof(InvalidOperationException).FullName!, StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains(InternalDetail, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(BrowserAccept, true)]
    [InlineData("application/json", false)]
    public async Task AFormWithTooManyFieldsIsRefusedInWritingToWhoAsksForAPage(string accept, bool written)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(log, cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Sending, UriKind.Relative));
        request.Headers.Accept.ParseAdd(accept);
        request.Content = new FormUrlEncodedContent(Enumerable.Range(0, new FormOptions().ValueCountLimit + 1).Select(_ => new KeyValuePair<string, string>("zqx", "1")));

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        ResponseHeadersTests.AssertHeaders(response);
        Assert.Equal((written, !written), (page.Contains(TooManyFieldsScreen.Explained, StringComparison.Ordinal), page.Length == 0));
    }

    [Fact]
    public async Task AMalformedFormIsRefusedWithoutSayingItHasTooManyFields()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(log, cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Sending, UriKind.Relative));
        request.Headers.Accept.ParseAdd(BrowserAccept);
        request.Content = new StringContent("zqx");
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("multipart/form-data");

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.BadRequest, string.Empty), (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken)));
    }

    [Fact]
    public async Task ABodyTooLargeIsNotSaidToBeAFormWithTooManyFields()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        await using var host = await StartAsync(log, cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Large, UriKind.Relative));
        request.Headers.Accept.ParseAdd(BrowserAccept);

        using var response = await host.SendAsync(request, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.RequestEntityTooLarge, string.Empty), (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken)));
    }

    [Fact]
    public async Task AFormThatStopsArrivingIsRefusedBeforeItReachesItsRoute()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var log = new RecordedLog();
        var reached = false;
        await using var host = await StartAsync(log, cancellationToken, () => reached = true);
        var address = new Uri(Assert.Single(host.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses));
        using var client = new TcpClient();
        await client.ConnectAsync(address.Host, address.Port, cancellationToken);
        await using var connection = client.GetStream();

        // The length announced never arrives whole.
        await connection.WriteAsync(Encoding.ASCII.GetBytes(
            $"POST {Stalled} HTTP/1.1\r\nHost: {address.Authority}\r\nCookie: {SessionCookie.Name}={host.SeedSession()}\r\n{SessionedHost.EncryptedMarker}: 1\r\n"
            + "Content-Type: application/x-www-form-urlencoded\r\nContent-Length: 9\r\n\r\nzqx"), cancellationToken);
        using var reader = new StreamReader(connection, Encoding.ASCII);
        List<string> head = [];
        while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 } line)
        {
            head.Add(line);
        }

        Assert.StartsWith("HTTP/1.1 408 ", head[0], StringComparison.Ordinal);
        Assert.False(reached);
    }

    private static Task<SessionedHost> StartAsync(ILoggerProvider log, CancellationToken cancellationToken, Action? stalled = null) =>
        SessionedHost.StartAsync(
            services => services.AddSingleton(log),
            routes =>
            {
                TransportSecurity.Map((IApplicationBuilder)routes);
                ScreenFailure.Use((IApplicationBuilder)routes);
                ScreenGate.Use((IApplicationBuilder)routes);
                _ = routes.MapGet(Failing, Fail).WithMetadata(ScreenAccess.Everyone);
                _ = routes.MapPost(Sending, SendAsync).WithMetadata(ScreenAccess.Everyone);
                _ = routes.MapPost(Stalled, () => stalled?.Invoke()).WithMetadata(ScreenAccess.Everyone);
                _ = routes.MapGet(Large, Refuse).WithMetadata(ScreenAccess.Everyone);
            },
            cancellationToken);

    private static Task SendAsync(HttpContext context) => RequestReader.FormAsync(context);

    private static IResult Refuse() => throw new BadHttpRequestException(InternalDetail, StatusCodes.Status413PayloadTooLarge);

    private static IResult Fail() => throw new InvalidOperationException(InternalDetail);
}
