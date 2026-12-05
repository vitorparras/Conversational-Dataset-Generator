using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The motive of a seal that did not hold (#558): the event verify_chain may say, in the reference, that the seal of this installation counts past the chain or holds another digest, after who
/// asked when someone did, and only as a failure that points at no event. Each test has a database of its own, because a failure taken leaves the chain broken.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodySealFailureListTests
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";

    [DatabaseTheory]
    [InlineData("requested-by/41/seal/count-below")]
    [InlineData("requested-by/41/seal/digest-differs")]
    [InlineData("seal/count-below")]
    public async Task AFailureOfTheSealIsTakenWithItsMotiveInTheReference(string reference)
    {
        await using var database = new CustodyDatabase();

        await database.RunAsOwnerAsync(Row($"NULL, true, 'custody_chain', 55801, 'verify_chain', 'verification_failed', NULL, '{reference}'"));

        Assert.Equal(1L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE step = 'verify_chain' AND reference = '{reference}'"));
    }

    [DatabaseTheory]
    [InlineData("verification_passed", "requested-by/41/seal/count-below")]
    [InlineData("verification_failed", "requested-by/41/seal/holds")]
    [InlineData("verification_failed", "requested-by/41/seal/")]
    [InlineData("verification_failed", "seal/digest-differs/requested-by/41")]
    [InlineData("verification_failed", "requested-by/041/seal/digest-differs")]
    public async Task TheMotiveIsOneOfTheTwoAndOnlyInAFailure(string reason, string reference)
    {
        await using var database = new CustodyDatabase();

        var refused = await database.RefusedToOwnerAsync(Row($"NULL, true, 'custody_chain', 55802, 'verify_chain', '{reason}', NULL, '{reference}'"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    [DatabaseFact]
    public async Task AFailureOfTheSealPointsAtNoEvent()
    {
        await using var database = new CustodyDatabase();
        await database.RunAsOwnerAsync(Row("NULL, true, 'custody_chain', 55803, 'verify_chain', 'verification_passed', NULL, NULL"));

        var refused = await database.RefusedToOwnerAsync(
            Row("NULL, true, 'custody_chain', 55804, 'verify_chain', 'verification_failed', (SELECT max(sequence) FROM public.custody_event), 'seal/digest-differs'"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    private static string Row(string values) => Insert + values + ")";
}
