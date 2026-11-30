using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202611261605 over a database that already holds batches: one reviewed with nothing found and never accepted, which the acceptance it guards would hold open forever, stops
/// it, in any domain, as the role that applies the migrations and that the row policy holds; the failure tells how many and which, nothing of their content, and leaves the database as
/// it was. Batches accepted, drawn and not reviewed, or not drawn let it through.
/// </summary>
[Trait("Category", "Database")]
public sealed class AcceptanceGuardStepTests
{
    private const string Step = "202611261605-acceptance-guard-and-sample-refusal";

    /// <summary>
    /// Batches with the identities given, written as the superuser with the references and the guards of the insert set aside, as no path of the product writes them: reviewed with
    /// nothing found and open, in the domains 1 and 2, unless <paramref name="stuck"/> is false; accepted; drawn and not reviewed; and not drawn.
    /// </summary>
    private static string Written(bool stuck) =>
        "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state, closed_at, review_sample, sampled_at, reviewed_by, reviewed_at) OVERRIDING SYSTEM VALUE VALUES "
        + (stuck ? "(41, 1, 1, 'known', 'open', NULL, '7,8', now(), 1, now()), (42, 2, 1, 'known', 'open', NULL, '9', now(), 1, now()), " : string.Empty)
        + "(43, 1, 1, 'known', 'accepted', now(), '5', now(), 1, now()), (44, 2, 1, 'known', 'open', NULL, '6', now(), NULL, NULL), (45, 1, 1, 'known', 'open', NULL, NULL, NULL, NULL, NULL); "
        + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private const string Kept =
        "SELECT pg_catalog.pg_get_constraintdef(oid) FROM pg_catalog.pg_constraint WHERE conname IN ('custody_event_reason_listed', 'custody_event_batch_shape') "
        + "UNION ALL SELECT p.prosrc FROM pg_catalog.pg_proc p WHERE p.proname = 'refuse_batch_change' "
        + "UNION ALL SELECT c.relforcerowsecurity::text FROM pg_catalog.pg_class c WHERE c.oid = 'content.ingestion_batch'::regclass";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task BatchesThatAreNotReviewedAndOpenLetTheStepThrough()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written(stuck: false));

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
    }

    [DatabaseFact]
    public async Task ABatchReviewedAndNotAcceptedInAnyDomainStopsTheStepAndNothingOfItStays()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written(stuck: true));
        var before = await database.FirstColumnAsOwnerAsync(Kept);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.StepFailed, Step, "P0001", false), (result.Outcome, result.Step, result.SqlState, result.Applied.Contains(Step)));
        Assert.Equal(before, await database.FirstColumnAsOwnerAsync(Kept));
    }

    [DatabaseFact]
    [SuppressMessage("Security", "CA2100", Justification = "The statement is the embedded step itself, never input.")]
    public async Task TheFailureTellsHowManyAndWhichToTheRoleThatAppliesTheMigrations()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written(stuck: true));
        await using var dataSource = NpgsqlDataSource.Create(database.OwnerConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(Adding.Sql, connection, transaction);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            "2 batches reviewed with nothing found and not accepted, which the acceptance guarded by this step would hold open with no path out: 41, 42",
            refused.MessageText);
    }
}
