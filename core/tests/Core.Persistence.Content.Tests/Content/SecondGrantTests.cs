using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// One grant in force per person and domain, outside the writing of the application: two grants written at once meet at the lock of the pair and one is refused, and the load of a
/// restore puts back what the copy has.
/// </summary>
[Trait("Category", "Database")]
public sealed class SecondGrantTests
{
    private const string Grant =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 1, now() + interval '60 days', 'zqx-finalidade: os testes', 'zqx-termo/2', function_name FROM public.person WHERE name = 'zqx-active'";

    private const string GrantOfAnotherFunction =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 1, now() + interval '60 days', 'zqx-finalidade: os testes', 'zqx-termo/2', 'Arbitragem' FROM public.person WHERE name = 'zqx-active' AND function_name <> 'Arbitragem' RETURNING id";

    private const string FunctionsInForce =
        "SELECT string_agg(g.function_name, ',' ORDER BY g.id) FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id "
        + "WHERE p.name = 'zqx-active' AND g.domain_id = 1 AND g.revoked_at IS NULL AND g.expires_at > now()";

    private const string RevokeAll = "UPDATE public.domain_grant SET revoked_at = now() WHERE revoked_at IS NULL";

    private const string InForce =
        "SELECT count(*) FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id "
        + "WHERE p.name = 'zqx-active' AND g.domain_id = 1 AND g.revoked_at IS NULL AND g.expires_at > now()";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TwoGrantsAtOnceLeaveOneInForce()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(RevokeAll);
        await using var connection = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var first = await connection.BeginTransactionAsync(Token);
        await using var command = new NpgsqlCommand(Grant, connection, first);

        _ = await command.ExecuteNonQueryAsync(Token);
        var later = world.ScalarAsync(Grant);
        await Contention.UntilSomeoneWaitsAsync(world, writing: later);
        await first.CommitAsync(Token);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => later);

        Assert.Equal((PostgresErrorCodes.ExclusionViolation, "domain_grant_one_in_force"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(1L, await world.ScalarAsync(InForce));
    }

    [DatabaseFact]
    public async Task GrantOfAnotherFunctionIsRefusedWhileTheFirstIsInForce()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.ScalarAsync(GrantOfAnotherFunction));
        var kept = await world.ScalarAsync(FunctionsInForce);
        await world.Database.RunAsOwnerAsync(RevokeAll);
        _ = await world.ScalarAsync(GrantOfAnotherFunction);

        Assert.Equal((PostgresErrorCodes.ExclusionViolation, "domain_grant_one_in_force"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(("Anotação", "Arbitragem"), (kept, await world.ScalarAsync(FunctionsInForce)));
    }

    [DatabaseFact]
    public async Task LoadOfARestorePutsBackTheGrantsOfTheCopy()
    {
        await using var world = await ContentWorld.CreateAsync();
        Assert.Equal(1L, await world.ScalarAsync(InForce));
        _ = await world.AsSuperuserAsync("INSERT INTO public.restore_window (state) VALUES ('opened')");

        _ = await world.ScalarAsync(Grant);

        Assert.Equal(2L, await world.ScalarAsync(InForce));
    }
}
