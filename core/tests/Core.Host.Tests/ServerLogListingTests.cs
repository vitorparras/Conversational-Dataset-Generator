using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Screens;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the server's log (issue #606, CA-1) over the real route, a folder that stands for the log and a migrated database for the chain it compares with: the lines of an interval
/// of up to seven days are listed, the newest first, with the instant, the role, the table and whether the line reads or writes, and never with the command or its text.
/// </summary>
[Trait("Category", "Database")]
public sealed class ServerLogListingTests
{
    private const string Day = "?de=2026-11-01&ate=2026-11-01";

    private static readonly DateTimeOffset Noon = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [DatabaseFact]
    public async Task ServerLogListsLinesWithoutTheCommandText()
    {
        var (status, body, page) = await ScreenAsync(Day, AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT"), AuditHost.AuditLine(Noon.AddMinutes(2), "SELECT", kind: "READ"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("zqx-text", body, StringComparison.Ordinal);
        Assert.Equal(2, ScreenPattern.RowsOf(page).Length);
    }

    [DatabaseFact]
    public async Task NewestLineReadsAndSaysOnlyThat()
    {
        var (_, _, page) = await ScreenAsync(Day, AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT"), AuditHost.AuditLine(Noon.AddMinutes(2), "SELECT", kind: "READ"));

        Assert.Equal(["01/11/2026 às 12:02 UTC", "aplicação", "public.person (banco cdg)", "Leitura", "Não se compara"], ScreenPattern.RowsOf(page)[0]);
    }

    [DatabaseFact]
    public async Task OldestLineWritesAndSaysOnlyThat()
    {
        var (_, _, page) = await ScreenAsync(Day, AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT"), AuditHost.AuditLine(Noon.AddMinutes(2), "SELECT", kind: "READ"));

        Assert.Equal(["01/11/2026 às 12:01 UTC", "aplicação", "public.person (banco cdg)", "Escrita", "Não se compara"], ScreenPattern.RowsOf(page)[1]);
    }

    [DatabaseFact]
    public async Task PageBeyondTheIntervalShowsTheLastOne()
    {
        var lines = Enumerable.Range(0, ServerLogScreen.PageSize + 1).Select(second => AuditHost.AuditLine(Noon.AddSeconds(second), "INSERT")).ToArray();

        var (status, _, page) = await ScreenAsync($"{Day}&pagina=999", lines);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Single(ScreenPattern.RowsOf(page));
        Assert.Equal("Página 2 de 2, 50 por página", page.QuerySelector("nav.pager [aria-current=page]")?.TextContent);
    }

    private static async Task<(HttpStatusCode Status, string Body, IHtmlDocument Page)> ScreenAsync(string query, params string[] lines)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var chain = NpgsqlDataSource.Create(MigratedDatabase.Database.AppConnectionString);
        await using var host = await AuditHost.StartAsync(cancellationToken, chain);
        host.WriteLog(lines);

        using var response = await host.ScreenAsync(query, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return (response.StatusCode, body, await new HtmlParser().ParseDocumentAsync(body, cancellationToken));
    }
}
