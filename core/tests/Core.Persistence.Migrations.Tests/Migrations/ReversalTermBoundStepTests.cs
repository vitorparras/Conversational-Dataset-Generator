using System.Globalization;
using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202611261603 over a database that already holds requests: the ones within 365 days take the ceiling of the term; one of more, which the check before it let through,
/// stops it, and the check stays the one before.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalTermBoundStepTests
{
    private const string Step = "202611261603-reversal-term-bound";

    /// <summary>
    /// Requests of the terms given, written as the superuser with the references set aside and the guards of the insert set aside and put back to ALWAYS in the same transaction, as
    /// the check before the step holds them; the database is this test's alone.
    /// </summary>
    private static string Written(params int[] terms) =>
        "BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.reversal_request DISABLE TRIGGER content_write_needs_intact_chain, DISABLE TRIGGER reversal_request_needs_event; "
        + "INSERT INTO content.reversal_request (domain_id, item_id, marker, requested_by, term_days, justification, dek_epoch, dek_wrapped) VALUES "
        + string.Join(", ", terms.Select(term => string.Create(CultureInfo.InvariantCulture, $"(1, 118, 'PESSOA_48291307', 1, {term}, decode('00', 'hex'), 1, decode('00', 'hex'))")))
        + "; ALTER TABLE content.reversal_request ENABLE ALWAYS TRIGGER content_write_needs_intact_chain, ENABLE ALWAYS TRIGGER reversal_request_needs_event; COMMIT";

    private const string Check = "SELECT pg_catalog.pg_get_constraintdef(oid) FROM pg_catalog.pg_constraint WHERE conname = 'reversal_request_term'";

    private static int Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step).Version;

    [DatabaseFact]
    public async Task RequestsWithinTheCeilingTakeIt()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(Written(1, 30, 365));

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["CHECK (((term_days >= 1) AND (term_days <= 365)))"], await database.FirstColumnAsOwnerAsync(Check));
    }

    [DatabaseFact]
    public async Task RequestAboveTheCeilingAlreadyWrittenStopsTheStepAndNothingOfItStays()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(Written(30, 366));

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.StepFailed, false), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["CHECK ((term_days > 0))"], await database.FirstColumnAsOwnerAsync(Check));
    }
}
