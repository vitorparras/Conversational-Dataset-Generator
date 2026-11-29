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

    /// <summary>
    /// The guards of the table, which run ALWAYS so that replica does not skip them, set aside while the rows are written and put back to ALWAYS in the same transaction: a refused
    /// row undoes the setting aside with it, and the database is this test's alone. Replica sets aside the references.
    /// </summary>
    private const string SetAside =
        "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.reversal_authorization DISABLE TRIGGER USER; "
        + "INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) VALUES ";

    private const string PutBack =
        "; ALTER TABLE content.reversal_authorization ENABLE ALWAYS TRIGGER content_write_needs_intact_chain, "
        + "ENABLE ALWAYS TRIGGER reversal_authorization_is_bounded, ENABLE ALWAYS TRIGGER reversal_authorization_needs_event, "
        + "ENABLE ALWAYS TRIGGER reversal_authorization_never_changes, ENABLE ALWAYS TRIGGER reversal_authorizations_are_never_emptied; COMMIT";

    /// <summary>An expired authorization, its renewal and one of another request in force, as the rules before the step let through.</summary>
    private const string Held =
        SetAside + "(1, 7, 1, now() - interval '3 days', now() - interval '2 days'), (1, 7, 2, now() - interval '1 day', now() + interval '6 days'), "
        + "(1, 8, 1, now() - interval '1 hour', now() + interval '7 days')" + PutBack;

    private const string TwoInForce =
        SetAside + "(1, 7, 1, now() - interval '1 hour', now() + interval '7 days'), (1, 7, 2, now() - interval '30 minutes', now() + interval '7 days')" + PutBack;

    private const string Guards =
        "SELECT tgname::text || ':' || tgenabled::text FROM pg_catalog.pg_trigger WHERE tgrelid = 'content.reversal_authorization'::regclass AND NOT tgisinternal ORDER BY tgname COLLATE \"C\"";

    private static readonly string[] GuardsAlways =
    [
        "content_write_needs_intact_chain:A", "reversal_authorization_is_bounded:A", "reversal_authorization_needs_event:A", "reversal_authorization_never_changes:A",
        "reversal_authorizations_are_never_emptied:A",
    ];

    private const string Exclusion = "SELECT conname::text FROM pg_catalog.pg_constraint WHERE conname = 'reversal_authorization_one_in_force'";

    private static int Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step).Version;

    [DatabaseFact]
    public async Task AuthorizationsTheRulesBeforeLetThroughTakeTheExclusion()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(Held);
        Assert.Equal(GuardsAlways, await database.FirstColumnAsOwnerAsync(Guards));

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
        Assert.Equal(GuardsAlways, await database.FirstColumnAsOwnerAsync(Guards));

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.StepFailed, false), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Empty(await database.FirstColumnAsOwnerAsync(Exclusion));
    }
}
