using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Custody;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Verification;

/// <summary>
/// The verification of the steps of the grant of a domain and of its revocation (#1180): the chain that holds them is whole, and the step or the reference of either changed outside the
/// system, to another value the table takes, is the first event that does not hold.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyVerifierDomainGrantTests
{
    private const string Untrusted = "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; ";
    private const string Trusted = "; ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";

    [DatabaseFact]
    public async Task ChainWithTheGrantAndItsRevocationIsWhole()
    {
        await using var database = new CustodyDatabase();
        await AppendGrantAndRevocationAsync(database);

        var verification = await (await VerifierAsync(database)).VerifyAsync(TestContext.Current.CancellationToken);

        Assert.Equal((true, 2L, null), (verification.Passed, verification.EventsRead, verification.FirstInconsistent));
    }

    [DatabaseTheory]
    [InlineData(1, "reference = 'zqx-termo/8'")]
    [InlineData(1, "step = 'domain_grant_revoked', reference = NULL")]
    [InlineData(2, "step = 'domain_granted', reference = 'zqx-termo/7'")]
    public async Task StepOrReferenceOfTheGrantChangedOutsideTheSystemIsTheFirstEventThatDoesNotHold(long sequence, string change)
    {
        await using var database = new CustodyDatabase();
        await AppendGrantAndRevocationAsync(database);
        await database.RunAsSuperuserAsync($"{Untrusted}UPDATE public.custody_event SET {change} WHERE sequence = {sequence}{Trusted}");

        var verification = await (await VerifierAsync(database)).VerifyAsync(TestContext.Current.CancellationToken);

        Assert.Equal((false, new InconsistentEvent(sequence, ChainInconsistency.DigestMismatch)), (verification.Passed, verification.FirstInconsistent));
    }

    private static async Task<CustodyVerifier> VerifierAsync(CustodyDatabase database) =>
        new(await database.DataSourceAsync(), TimeProvider.System);

    private static async Task AppendGrantAndRevocationAsync(CustodyDatabase database)
    {
        var chain = await database.ChainAsync();
        foreach (var custodyEvent in new[] { CustodyEvent.DomainGranted(CustodyAuthor.System, 41, "zqx-termo/7"), CustodyEvent.DomainGrantRevoked(CustodyAuthor.System, 41) })
        {
            Assert.Equal(CustodyOutcome.Appended, (await chain.AppendAsync(custodyEvent, TestContext.Current.CancellationToken)).Outcome);
        }
    }
}
