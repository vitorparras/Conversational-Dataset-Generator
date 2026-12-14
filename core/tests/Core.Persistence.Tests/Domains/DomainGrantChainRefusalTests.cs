using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// When the chain refuses the event of a grant, of a revocation or of a renewal, the grant is not written nor revoked (#1134): the row and the event are one transaction. The class has a database of its
/// own, since it breaks the chain and the chain does not mend.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantChainRefusalTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    // The grants, the grants not revoked and the last event: what neither the refused grant, nor the refused revocation, nor the refused renewal may change.
    private const string Written =
        "SELECT concat_ws(';', (SELECT count(*) FROM public.domain_grant), (SELECT count(*) FROM public.domain_grant WHERE revoked_at IS NULL), (SELECT max(sequence) FROM public.custody_event))";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AGrantARevocationOrARenewalTheChainRefusesLeavesNoRowAndNoEvent()
    {
        owner = await database.OwnerAsync();
        var writing = new DomainGrantRegistry(owner);
        var domain = await GrantsDatabase.NewDomainAsync(owner);
        var (_, granted) = await database.NewCuratorAsync();
        var (renewer, refused) = await database.NewCuratorAsync();
        var screen = new DomainGrantRegistry(await database.ApplicationAsync());
        _ = await writing.GrantAsync(granted, domain, GrantsDatabase.Terms(30), Token);
        await BreakTheChainAsync();
        var before = await database.TextAsync(Written);

        DomainGrantOutcome[] outcomes =
        [
            await writing.GrantAsync(refused, domain, GrantsDatabase.Terms(30), Token),
            await writing.RevokeAsync(granted, domain, Token),
            await screen.RenewAsync(renewer, granted, domain, GrantsDatabase.Today(60), Token),
        ];

        Assert.Equal([DomainGrantOutcome.ChainRefused, DomainGrantOutcome.ChainRefused, DomainGrantOutcome.ChainRefused], outcomes);
        Assert.Equal(before, await database.TextAsync(Written));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    // One event changed outside the system, and a verification that failed and was recorded: from then on the chain refuses every event.
    private async Task BreakTheChainAsync()
    {
        var name = new NpgsqlConnectionStringBuilder((await database.ScratchAsync()).OwnerConnectionString).Database;
        var superuser = new NpgsqlConnectionStringBuilder((await PostgresFixture.SharedAsync()).SuperuserConnectionString) { Database = name, Pooling = false }.ConnectionString;
        await using (var connection = await Sql.OpenAsync(superuser))
        {
            await using var command = new NpgsqlCommand(
                "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1; "
                + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed",
                connection);
            _ = await command.ExecuteNonQueryAsync(Token);
        }

        var failed = await new CustodyVerifier(await database.ApplicationAsync(), TimeProvider.System).VerifyAsync(Token);
        Assert.False(failed.Passed);
    }
}
