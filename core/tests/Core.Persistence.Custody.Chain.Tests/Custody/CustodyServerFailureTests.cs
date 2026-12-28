using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>A failure of the server while the event is added is told apart from a refusal of the event, so that whoever asked can try again.</summary>
public sealed class CustodyServerFailureTests
{
    private static readonly CustodyEvent Pending = CustodyEvent.Of(
        CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, 1), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);

    [Theory]
    [InlineData("40P01")]
    [InlineData("53300")]
    [InlineData("55P03")]
    [InlineData("57014")]
    [InlineData("57P01")]
    [InlineData("57P03")]
    [InlineData("58030")]
    public void FailureOfTheServerIsCarried(string sqlState)
    {
        var failed = new PostgresException("zqx", "ERROR", "ERROR", sqlState);

        var thrown = Assert.Throws<InvalidOperationException>(() => CustodyTransaction.Refused(failed, Pending));

        Assert.Same(failed, thrown.InnerException);
        Assert.DoesNotContain("zqx", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("42501")]
    [InlineData("23514")]
    public void RefusalOfTheEventIsNotTakenForAFailureOfTheServer(string sqlState)
    {
        var failed = new PostgresException("zqx", "ERROR", "ERROR", sqlState);

        Assert.Null(Assert.Throws<InvalidOperationException>(() => CustodyTransaction.Refused(failed, Pending)).InnerException);
    }
}
