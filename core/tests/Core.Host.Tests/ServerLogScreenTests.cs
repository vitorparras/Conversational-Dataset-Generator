using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.ServerGuarantees;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the server's log (issue #606) over the real route and a folder that stands for the log, in what it answers before it asks the chain: an interval longer than seven days
/// is said on its field (CA-2), an interval with more lines than an answer carries is explained (CA-2), a log that cannot be read says what to do next, and the interval and the page live
/// in the address (decision 0051).
/// </summary>
public sealed class ServerLogScreenTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task IntervalLongerThanSevenDaysIsSaidOnTheField()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.ScreenAsync("?de=2026-11-20&ate=2026-11-27", cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync(cancellationToken), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("true", page.QuerySelector("#registro-ate")?.GetAttribute("aria-invalid"));
        Assert.Equal("O intervalo passa de 7 dias. Escolha um fim até 26/11/2026.", page.QuerySelector("#registro-ate-erro")?.TextContent);
        Assert.Equal("2026-11-27", page.QuerySelector("#registro-ate")?.GetAttribute("value"));
        Assert.Null(page.QuerySelector("table"));
        Assert.Equal(
            (new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), ServerLogScreen.Problem.None),
            ServerLogScreen.IntervalOf("2026-11-20", "2026-11-26"));
    }

    [Fact]
    public async Task EndBeforeTheStartIsSaidOnTheField()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.ScreenAsync("?de=2026-11-20&ate=2026-11-19", cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync(cancellationToken), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("true", page.QuerySelector("#registro-ate")?.GetAttribute("aria-invalid"));
        Assert.Equal("O fim vem antes do início.", page.QuerySelector("#registro-ate-erro")?.TextContent);
        Assert.Null(page.QuerySelector("table"));
    }

    [Fact]
    public async Task ClosedFileCutShortIsAWarningInTheHostsLogBeforeTheChainIsAsked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteCutLog(Noon.AddMinutes(1));

        using var response = await host.ScreenAsync("?de=2026-11-01&ate=2026-11-01", cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync(cancellationToken), cancellationToken);

        var trace = Assert.Single(host.Logged, line => line.Contains("postgresql-a.csv", StringComparison.Ordinal));
        Assert.Contains("cortada", trace, StringComparison.Ordinal);
        // The host of this test has no chain to reach, so the screen goes on past the cut file and stops at the chain, with the page of a service unavailable.
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "Falha ao abrir a página"), (response.StatusCode, page.QuerySelector("h1")?.TextContent));
        Assert.Null(page.QuerySelector("table"));
    }

    [Fact]
    public async Task TooManyLinesAreExplained()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(Noon.AddMinutes(1), [.. Enumerable.Repeat("INSERT", 10_001)]);

        using var response = await host.ScreenAsync("?de=2026-11-01&ate=2026-11-02", cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync(cancellationToken), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Erro: o intervalo tem mais de 10000 linhas. Escolha um período menor.", page.QuerySelector(".notice[role=alert] p")?.TextContent);
        Assert.Equal(("2026-11-01", "2026-11-02"), (page.QuerySelector("#registro-de")?.GetAttribute("value"), page.QuerySelector("#registro-ate")?.GetAttribute("value")));
        Assert.Null(page.QuerySelector("table"));
    }

    [Fact]
    public async Task UnreadableLogIsSaidWithTheNextStep()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT", zone: "-03"));

        using var response = await host.ScreenAsync("?de=2026-11-01&ate=2026-11-01", cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(body, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(
            "Erro: registro do servidor indisponível. Peça a quem administra o servidor que confira o registro de leitura e escrita.",
            page.QuerySelector(".notice[role=alert] p")?.TextContent);
        Assert.Null(page.QuerySelector("form.filter"));
        Assert.DoesNotContain("-03", body, StringComparison.Ordinal);
        Assert.Contains(host.Logged, line => line.Contains("postgresql-a.csv", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OperationOfAReadingSaysOnlyLeitura() =>
        Assert.Equal("Leitura", await OperationShownAsync("READ", "SELECT"));

    [Fact]
    public async Task OperationOfAWritingSaysOnlyEscrita() =>
        Assert.Equal("Escrita", await OperationShownAsync("WRITE", "UPDATE"));

    [Fact]
    public async Task OperationOfAnotherClassSaysTheClassAsTheServerWroteIt() =>
        Assert.Equal("DDL", await OperationShownAsync("DDL", "CREATE TABLE"));

    [Fact]
    public async Task FilterAndPageLiveInTheAddress()
    {
        var at = new DateTimeOffset(2026, 11, 2, 9, 41, 0, TimeSpan.Zero);
        var lines = Enumerable.Range(0, ServerLogScreen.PageSize)
            .Select(_ => new ServerLogScreen.Line(new ServerAuditEntry(at, "app", "cdg", "READ", "SELECT", "TABLE", "content.item_text"), AuditLineVerdict.Conforms))
            .ToArray();

        var page = await ScreenPattern.DocumentAsync(typeof(ServerLogScreen), new Dictionary<string, object?>
        {
            [nameof(ServerLogScreen.From)] = "2026-11-01",
            [nameof(ServerLogScreen.Until)] = "2026-11-02",
            [nameof(ServerLogScreen.Lines)] = lines,
            [nameof(ServerLogScreen.Total)] = 120,
            [nameof(ServerLogScreen.Page)] = 2,
            [nameof(ServerLogScreen.Conforms)] = true,
            [nameof(ServerLogScreen.ApplicationRole)] = "app",
            [nameof(ServerLogScreen.Database)] = "cdg",
        });

        var form = page.QuerySelector("form.filter");
        Assert.Equal(("get", ScreenPaths.ServerLog), (form?.GetAttribute("method"), form?.GetAttribute("action")));
        Assert.Equal(
            [("de", "2026-11-01"), ("ate", "2026-11-02")],
            form!.QuerySelectorAll("input").Select(input => (input.GetAttribute("name"), input.GetAttribute("value"))));
        Assert.Equal(
            ["/auditoria/servidor?de=2026-11-01&ate=2026-11-02&pagina=1", "/auditoria/servidor?de=2026-11-01&ate=2026-11-02&pagina=3"],
            page.QuerySelectorAll("nav.pager a").Select(link => link.GetAttribute("href")));
        Assert.Equal("Página 2 de 3, 50 por página", page.QuerySelector("nav.pager [aria-current=page]")?.TextContent);
    }

    private static async Task<string> OperationShownAsync(string kind, string command)
    {
        var line = new ServerLogScreen.Line(new ServerAuditEntry(Noon, "app", "cdg", kind, command, "TABLE", "public.person"), AuditLineVerdict.Conforms);
        var page = await ScreenPattern.DocumentAsync(typeof(ServerLogScreen), new Dictionary<string, object?>
        {
            [nameof(ServerLogScreen.From)] = "2026-11-01",
            [nameof(ServerLogScreen.Until)] = "2026-11-01",
            [nameof(ServerLogScreen.Lines)] = new[] { line },
            [nameof(ServerLogScreen.Total)] = 1,
            [nameof(ServerLogScreen.ApplicationRole)] = "app",
            [nameof(ServerLogScreen.Database)] = "cdg",
        });
        return Assert.Single(ScreenPattern.RowsOf(page))[3];
    }
}
