using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The step of the tampering over a chain that already has events: they stay as they were, nothing is pending, and the chain takes the record from then on.</summary>
[Trait("Category", "Database")]
public sealed class ChainTamperingStepTests
{
    private const string Step = "202612282000-chain-tampering";
    private const string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Administração técnica'); "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (1, 'person', 1, 'person_created', 'administrative_act')";

    private const string Before = "SELECT to_jsonb(e)::text FROM public.custody_event e WHERE sequence = 1";
    private const string Pending = "SELECT public.export_tampering_pending(1)::text";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task EventsOfBeforeStayAndNothingIsPendingUntilATamperingIsRecorded()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);
        var before = await ReadAsync(database, Before);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal((Assert.IsType<string>(before), "false"), (await ReadAsync(database, Before), await ReadAsync(database, Pending)));
        await database.ExecuteAsSuperuserAsync(
            "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES (1, 'custody_chain', 0, 'tampering_recorded', 'administrative_act', 'zqx-laudo/1')");
        Assert.Equal("true", await ReadAsync(database, Pending));
    }

    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
