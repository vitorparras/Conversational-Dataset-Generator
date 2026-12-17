using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Reversal;

/// <summary>What the request to reverse a marker refuses before any connection opens.</summary>
public sealed class ReversalGuardTests
{
    [Fact]
    public async Task IncompleteRequestNamesEveryFieldItLacksBeforeAnyConnectionOpens()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var requests = new ReversalRequests(dataSource, custody.Content, TimeProvider.System);

        var asked = await requests.AskAsync(1, 1, new ReversalRequestDraft { Item = "1", Reason = "motivo zqx" }, TestContext.Current.CancellationToken);

        Assert.Equal((ReversalOutcome.Incomplete, null), (asked.Outcome, asked.Id));
        Assert.Equal([ReversalRequestField.Term, ReversalRequestField.Use], asked.Missing);
    }
}
