using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step of the delivery of an export over a database restored from a copy made before it, with a request approved and a production of it stopped: the step applies, none of them changes,
/// no delivery is there, and the chain of before takes the event of a delivery from then on.
/// </summary>
[Trait("Category", "Database")]
public sealed class ExportDeliveryStepTests
{
    private const string Step = "202612291700-export-delivery";

    /// <summary>A request and its approval, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts them back, and their events in the chain.</summary>
    private const string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Curadoria do acervo'), ('zqx-b', 'Curadoria do acervo'); "
        + "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.export_request DISABLE TRIGGER USER; ALTER TABLE content.export_decision DISABLE TRIGGER USER; ALTER TABLE content.export_run DISABLE TRIGGER USER; "
        + "INSERT INTO content.export_request (id, domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by) "
        + "OVERRIDING SYSTEM VALUE VALUES (9, 1, 5, 'zqx_restrito', false, repeat('a', 64), '{}', '\\x01', '\\x01', 1, '\\x01', 1); "
        + "INSERT INTO content.export_decision (domain_id, request_id, outcome, decided_by, decided_at, valid_until) VALUES (1, 9, 'approved', 2, now(), now() + interval '7 days'); "
        + "INSERT INTO content.export_run (domain_id, request_id, asked_by, state, started_at, stopped_at, ended_at, core_version, sanitization_version) "
        + "VALUES (1, 9, 1, 'blocked', now(), 2, now(), '0.1.0', repeat('c', 64)); ALTER TABLE content.export_run ENABLE TRIGGER USER; "
        + "ALTER TABLE content.export_decision ENABLE TRIGGER USER; ALTER TABLE content.export_request ENABLE TRIGGER USER; COMMIT; "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES "
        + "(1, false, 'export_request', 9, 'export_requested', 'administrative_act', 'campanha=5;itens=1;fora=0;conjunto=' || repeat('a', 64)); "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES "
        + "(2, false, 'export_request', 9, 'export_approved', 'administrative_act', 'campanha=5;itens=1;fora=0;conjunto=' || repeat('a', 64) || ';pediu=1;ate=20270103T120000Z'); "
        + "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) VALUES "
        + "(true, 'export_request', 9, 'export_blocked', 'administrative_act', 'producao=1;conferencia=2;nucleo=0.1.0;sanitizacao=' || repeat('c', 64))";

    // The migration verifies the chain and records the verdict after the three events of before.
    private const string Everything =
        "SELECT (SELECT string_agg(to_jsonb(e)::text, E'\\n' ORDER BY sequence) FROM public.custody_event e WHERE sequence <= 3) || (SELECT string_agg(to_jsonb(r)::text, E'\\n') FROM content.export_request r) "
        + "|| (SELECT string_agg(to_jsonb(d)::text, E'\\n') FROM content.export_decision d) || (SELECT string_agg(to_jsonb(u)::text, E'\\n') FROM content.export_run u)";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task RequestAndProductionOfBeforeStayAsTheyWereAndNoDeliveryIsThere()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);
        var before = await ReadAsync(database, Everything);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(Assert.IsType<string>(before), await ReadAsync(database, Everything));
        Assert.Equal("0", await ReadAsync(database, "SELECT count(*)::text FROM content.export_delivery"));
        await database.ExecuteAsSuperuserAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES (1, false, 'export_request', 9, 'export_delivered', 'administrative_act', "
            + "'entrega=1;producao=1;marca=BCDFGHJKLMNP;conteudo=' || repeat('a', 64) || ';arquivo=' || repeat('b', 64) || ';condicao=zqx_restrito')");
        Assert.Equal("1", await ReadAsync(database, "SELECT count(*)::text FROM public.custody_event WHERE step = 'export_delivered'"));
    }

    // Read as the superuser, past the row policy of the domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
