using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step that leaves a report to someone other than who made it, over a report still open whose author curates the domain by then: the step applies, the report stays as it was, its author
/// decides it no more and someone else does.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReportDecidedByAnotherStepTests
{
    private const string Step = "202612291600-report-decided-by-another";

    private const string People =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Anotação'), ('zqx-b', 'Curadoria do acervo')";

    /// <summary>A report by who annotates, with the references of the item set aside and every guard of the report in force, and its event.</summary>
    private const string Reported =
        "BEGIN; SELECT set_config('app.actor', 'person:1', true), set_config('app.domain', '1', true); SET LOCAL session_replication_role = replica; "
        + "INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) VALUES (1, 7, 0, 3, 'code-point', 1, 'name', 1); "
        + "SET LOCAL session_replication_role = origin; "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES (1, false, 'report', 1, 'report_recorded', 'administrative_act', 'item/7'); COMMIT";

    private const string Report = "SELECT to_jsonb(r)::text FROM content.personal_data_report r";
    private const string State = "SELECT state || ':' || coalesce(decided_by::text, '') FROM content.personal_data_report";

    private static MigrationStep Changing => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task OpenReportOfWhoCuratesStaysAndIsDecidedBySomeoneElse()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Changing.Version)]);
        await database.ExecuteAsSuperuserAsync(People);
        await database.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        await database.ExecuteAsSuperuserAsync(Reported);
        await SeededGrants.ChangeAsync(database, 1, "zqx-dominio-a", "Curadoria do acervo");
        var before = await ReadAsync(database, Report);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(Assert.IsType<string>(before), await ReadAsync(database, Report));
        var confirming = await Assert.ThrowsAsync<PostgresException>(() => DecideAsync(database, 1, "confirmed"));
        var rejecting = await Assert.ThrowsAsync<PostgresException>(() => DecideAsync(database, 1, "rejected"));
        Assert.All([confirming, rejecting], refused => Assert.Equal(("CE007", "personal_data_report_decided_by_another"), (refused.SqlState, refused.ConstraintName)));
        Assert.Equal("open:", await ReadAsync(database, State));
        await DecideAsync(database, 2, "rejected");
        Assert.Equal("rejected:2", await ReadAsync(database, State));
    }

    private static Task DecideAsync(ScratchDatabase database, long person, string state) => database.ExecuteAsSuperuserAsync(
        $"BEGIN; SELECT set_config('app.actor', 'person:{person}', true), set_config('app.domain', '1', true); "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + $"VALUES ({person}, false, 'report', 1, 'report_{state}', 'administrative_act', 'item/7'); "
        + $"UPDATE content.personal_data_report SET state = '{state}', decided_by = {person}; COMMIT");

    // Read as the superuser, past the row policy of the domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
