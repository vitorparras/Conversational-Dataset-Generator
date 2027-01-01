using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The step that gives the reports a motive for a credential or a secret, over reports of every motive of before: they stay as they were, and the list takes the new one and no other.</summary>
[Trait("Category", "Database")]
public sealed class ReportMotiveCredentialStepTests
{
    private const string Step = "202701012000-report-motive-credential";
    private const string Reports = "SELECT string_agg(to_jsonb(r)::text, ',' ORDER BY id) FROM content.personal_data_report r";

    private static MigrationStep Listing => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task ReportsOfBeforeStayAndOnlyTheNewMotiveIsTaken()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Listing.Version)]);
        await database.ExecuteAsSuperuserAsync("ALTER TABLE content.personal_data_report DISABLE TRIGGER personal_data_report_needs_event");
        foreach (var motive in new[] { "name", "place", "context", "contact", "other" })
        {
            await ReportAsync(database, motive);
        }

        var early = await Assert.ThrowsAsync<PostgresException>(() => ReportAsync(database, "credential"));
        var before = await SuperuserReading.TextAsync(database, Reports);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(Assert.IsType<string>(before), await SuperuserReading.TextAsync(database, Reports));
        await ReportAsync(database, "credential");
        var unlisted = await Assert.ThrowsAsync<PostgresException>(() => ReportAsync(database, "zqx"));
        Assert.All([early, unlisted], refused => Assert.Equal((PostgresErrorCodes.CheckViolation, "personal_data_report_motive_listed"), (refused.SqlState, refused.ConstraintName)));
    }

    /// <summary>A report of its own, with the references set aside and the guard of its event off: only the list of the table answers.</summary>
    private static Task ReportAsync(ScratchDatabase database, string motive) => database.ExecuteAsSuperuserAsync(
        "BEGIN; SET LOCAL session_replication_role = replica; "
        + "INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) "
        + $"VALUES (1, 7, 0, 3, 'code-point', 1, '{motive}', 1); COMMIT");
}
