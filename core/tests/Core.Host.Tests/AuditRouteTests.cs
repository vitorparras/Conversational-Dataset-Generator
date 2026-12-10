using System.Net;
using System.Text.Json;

namespace Core.Host.Tests;

/// <summary>
/// The route that lists what the server's audit log holds is one of a live session, refuses an interval that is not two instants in order,
/// answers 503 when the log cannot be read, and carries no text of any statement (issue #60, part 2).
/// </summary>
public sealed class AuditRouteTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private const string Interval = "?from=2026-11-01T12:00:00Z&to=2026-11-01T13:00:00Z";

    [Fact]
    public async Task RequestWithoutASessionGets401PointingAtTheEntry()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.GetAsync(Interval, withSession: false, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListingOfTheIntervalHasTheRoleTheClassTheCommandAndTheObjectAndNoTextOfAStatement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(Noon.AddMinutes(1), "INSERT", "UPDATE");

        using var response = await host.GetAsync(Interval, withSession: true, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("zqx-text", body, StringComparison.Ordinal);
        using var listed = JsonDocument.Parse(body);
        var entries = listed.RootElement.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(["INSERT", "UPDATE"], entries.Select(entry => entry.GetProperty("command").GetString()));
        Assert.Equal(("app", "WRITE", "public.person"), (Text(entries[0], "role"), Text(entries[0], "class"), Text(entries[0], "objectName")));
        Assert.Empty(listed.RootElement.GetProperty("cutOffFiles").EnumerateArray());
    }

    [Fact]
    public async Task ClosedFileCutShortByTheServersFallIsNamedInTheAnswerAndTheLinesBeforeItAreListed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteCutLog(Noon.AddMinutes(1));

        using var response = await host.GetAsync(Interval, withSession: true, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var listed = JsonDocument.Parse(body);
        Assert.Equal(["INSERT", "DELETE"], listed.RootElement.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("command").GetString()));
        Assert.Equal(["postgresql-a.csv"], listed.RootElement.GetProperty("cutOffFiles").EnumerateArray().Select(file => file.GetString()));
    }

    [Fact]
    public async Task ClosedFileCutShortIsAWarningInTheHostsLogWithItsNameAndNothingOfTheLog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteCutLog(Noon.AddMinutes(1));

        using var response = await host.GetAsync(Interval, withSession: true, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var trace = Assert.Single(host.Logged, line => line.Contains("postgresql-a.csv", StringComparison.Ordinal));
        Assert.All(["zqx-text", "public.person", "AUDIT", "UPDATE"], marker => Assert.DoesNotContain(marker, string.Join('\n', host.Logged), StringComparison.Ordinal));
        Assert.Contains("cortada", trace, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-11-01T12:00:00Z")]
    [InlineData("?from=2026-11-01T13:00:00Z&to=2026-11-01T12:00:00Z")]
    [InlineData("?from=2026-11-01T12:00:00Z&to=2026-11-01T12:00:00Z")]
    [InlineData("?from=2026-11-01T12:00:00&to=2026-11-01T13:00:00")]
    [InlineData("?from=ontem&to=hoje")]
    public async Task IntervalThatIsNotTwoInstantsWithAZoneInOrderIsRefusedWith400AndWhatIsAccepted(string query)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.GetAsync(query, withSession: true, cancellationToken);

        Assert.Contains("from e to", await RefusalOfAsync(response, cancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IntervalWiderThanAWeekIsRefusedWith400AndTheMostItAccepts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.GetAsync("?from=2026-11-01T12:00:00Z&to=2026-11-08T12:00:01Z", withSession: true, cancellationToken);

        Assert.Contains("7 dias", await RefusalOfAsync(response, cancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IntervalOfExactlyAWeekIsAccepted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);

        using var response = await host.GetAsync("?from=2026-11-01T12:00:00Z&to=2026-11-08T12:00:00Z", withSession: true, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task IntervalWithMoreLinesThanAnAnswerCarriesIsRefusedWith400AndTheMostItAccepts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(Noon.AddMinutes(1), [.. Enumerable.Repeat("INSERT", 10_001)]);

        using var response = await host.GetAsync("?from=2026-11-01T12:00:00Z&to=2026-11-03T12:00:00Z", withSession: true, cancellationToken);

        Assert.Contains("10000 linhas", await RefusalOfAsync(response, cancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LogThatCannotBeReadAnswers503WithoutSayingWhy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT", zone: "-03"));

        using var response = await host.GetAsync(Interval, withSession: true, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("-03", await response.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Answer503LeavesATraceWithTheFileAndTheTypeOfTheFailureAndNothingOfTheLog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuditHost.StartAsync(cancellationToken);
        host.WriteLog(AuditHost.AuditLine(Noon.AddMinutes(1), "INSERT", zone: "-03"));

        using var response = await host.GetAsync(Interval, withSession: true, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var trace = Assert.Single(host.Logged, line => line.Contains("postgresql-a.csv", StringComparison.Ordinal));
        Assert.StartsWith("Error: ", trace, StringComparison.Ordinal);
        Assert.Contains("InvalidDataException", trace, StringComparison.Ordinal);
        Assert.All(["zqx-text", "public.person", "-03", "AUDIT"], marker => Assert.DoesNotContain(marker, string.Join('\n', host.Logged), StringComparison.Ordinal));
    }

    private static string? Text(JsonElement entry, string name) => entry.GetProperty(name).GetString();

    /// <summary>Checks the answer is a problem of 400 and returns its <c>detail</c>, which says what is accepted.</summary>
    private static async Task<string> RefusalOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal(
            (HttpStatusCode.BadRequest, "application/problem+json", 400),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, body.RootElement.GetProperty("status").GetInt32()));
        return body.RootElement.GetProperty("detail").GetString() ?? string.Empty;
    }
}
