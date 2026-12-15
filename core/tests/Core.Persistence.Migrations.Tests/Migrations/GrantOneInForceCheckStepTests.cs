using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202612151200 over a database that already holds grants: an expired one, a revoked one and the one in force of the same person and domain, beside those of another domain and
/// of another person, let it apply; two in force for one person in one domain stop it, and no grant is chosen nor revoked.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantOneInForceCheckStepTests
{
    private const string Step = "202612151200-grant-one-in-force-check";

    private const string People =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'), ('zqx-dominio-b'); "
        + "INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Anotação'), ('zqx-b', 'Anotação'); ";

    private const string Granted =
        "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, revoked_at, revoked_by, purpose, term_reference, function_name) "
        + "SELECT v.person, v.domain, now() - interval '9 days', now() + v.days * interval '1 day', CASE WHEN v.revoked THEN now() END, CASE WHEN v.revoked THEN 'zqx' END, "
        + "'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação' FROM (VALUES ";

    private const string OneInForce = People + Granted + "(1, 1, -1, false), (1, 1, 30, true), (1, 1, 30, false), (1, 2, 30, false), (2, 1, 30, false)) AS v (person, domain, days, revoked)";

    // The trigger that came before the step refuses the second, so it is set aside: the database as it was when the second was written.
    private const string TwoInForce =
        People + "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_one_in_force; " + Granted
        + "(1, 1, 30, false), (1, 1, 20, false), (2, 1, 30, false)) AS v (person, domain, days, revoked); "
        + "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_one_in_force";

    private const string InForce =
        "SELECT person_id || '/' || domain_id || ':' || count(*) FROM public.domain_grant WHERE revoked_at IS NULL AND expires_at > now() GROUP BY person_id, domain_id ORDER BY 1";

    private static int Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step).Version;

    [DatabaseFact]
    public async Task OneGrantInForcePerPersonAndDomainLetsTheStepApply()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(OneInForce);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["1/1:1", "1/2:1", "2/1:1"], await database.FirstColumnAsOwnerAsync(InForce));
    }

    [DatabaseFact]
    public async Task TwoGrantsInForceStopTheStepAndBothStay()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding)]);
        await database.ExecuteAsSuperuserAsync(TwoInForce);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.StepFailed, Step, PostgresErrorCodes.ExclusionViolation), (result.Outcome, result.Step, result.SqlState));
        Assert.Equal(["1/1:2", "2/1:1"], await database.FirstColumnAsOwnerAsync(InForce));
    }
}
