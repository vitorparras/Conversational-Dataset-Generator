using System.Net;
using AngleSharp.Html.Parser;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the server's log (issue #606, CA-1) over the real route, a folder that stands for the log and a migrated database for the chain it compares with: the lines of an interval
/// of up to seven days are listed, the newest first, with the instant, the role, the table and the operation, and never with the text of the command.
/// </summary>
[Trait("Category", "Database")]
public sealed class ServerLogListingTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [DatabaseFact]
    public async Task ServerLogListsLinesWithoutTheCommandText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var chain = NpgsqlDataSource.Create(MigratedDatabase.Database.AppConnectionString);
        await using var host = await AuditHost.StartAsync(cancellationToken, chain);
        host.WriteLog(Noon.AddMinutes(1), "INSERT", "UPDATE");

        using var response = await host.ScreenAsync("?de=2026-11-01&ate=2026-11-01", cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var page = await new HtmlParser().ParseDocumentAsync(body, cancellationToken);

        foreach (var shape in page.QuerySelectorAll(".mark__shape"))
        {
            shape.Remove();
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("zqx-text", body, StringComparison.Ordinal);
        Assert.Equal(
            [
                ["01/11/2026 às 12:01 UTC", "aplicação", "public.person (banco cdg)", "Escrita (UPDATE)", "Não se compara"],
                ["01/11/2026 às 12:01 UTC", "aplicação", "public.person (banco cdg)", "Escrita (INSERT)", "Não se compara"],
            ],
            page.QuerySelectorAll("tbody tr").Select(row => row.Children.Select(cell => cell.TextContent.Replace('\u00a0', ' ').Trim()).ToArray()));
    }
}
