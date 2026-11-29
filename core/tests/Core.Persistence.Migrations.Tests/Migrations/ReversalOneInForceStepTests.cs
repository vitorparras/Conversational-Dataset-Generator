using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202611261601 (issue 915) over a database that already holds authorizations: the ones the rules before it let through, an expired one, its renewal and one of another
/// request in force, take the exclusion of a second in force without a refusal; two of one request in force at once, the defect the step closes, stop it, and it is undone.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalOneInForceStepTests
{
    private const string Step = "202611261601-reversal-copy-and-lock";

    /// <summary>Rows written as the superuser with the checks of the references and the triggers set aside, as a database of before the step may hold them.</summary>
    private const string Held =
        "SET session_replication_role = replica; "
        + "INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) VALUES "
        + "(1, 7, 1, now() - interval '3 days', now() - interval '2 days'), (1, 7, 2, now() - interval '1 day', now() + interval '6 days'), "
        + "(1, 8, 1, now() - interval '1 hour', now() + interval '7 days')";

    private const string TwoInForce =
        "SET session_replication_role = replica; "
        + "INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) VALUES "
        + "(1, 7, 1, now() - interval '1 hour', now() + interval '7 days'), (1, 7, 2, now() - interval '30 minutes', now() + interval '7 days')";

    private const string Exclusion = "SELECT conname::text FROM pg_catalog.pg_constraint WHERE conname = 'reversal_authorization_one_in_force'";

    private static int Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step).Version;

    [DatabaseFact]
    public async Task AuthorizationsTheRulesBeforeLetThroughTakeTheExclusion()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(Held);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["reversal_authorization_one_in_force"], await database.FirstColumnAsOwnerAsync(Exclusion));
    }

    [DatabaseFact]
    public async Task TwoInForceAlreadyWrittenStopTheStepAndNothingOfItStays()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(TwoInForce);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.StepFailed, false), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Empty(await database.FirstColumnAsOwnerAsync(Exclusion));
    }
}
