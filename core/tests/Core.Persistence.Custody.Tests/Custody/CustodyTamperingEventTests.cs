using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of a tampering recorded and of the decision on it: by the person, about the chain or the domain, with the document given.</summary>
public sealed class CustodyTamperingEventTests
{
    [Fact]
    public void RecordNamesThePersonTheChainAndTheDocument()
    {
        var recorded = CustodyEvent.TamperingRecorded(3, "zqx-laudo/1");

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.CustodyChain, 0), CustodyStep.TamperingRecorded, CustodyReason.AdministrativeAct, "zqx-laudo/1"),
            (recorded.Author, recorded.Item, recorded.Step, recorded.Reason, recorded.Reference));
    }

    [Fact]
    public void DecisionNamesThePersonTheDomainAndTheDocument()
    {
        var decided = CustodyEvent.TamperingDecided(4, 2, "zqx-decisao/1");

        Assert.Equal(
            (CustodyAuthor.Person(4), new CustodyItem(CustodyItemKind.Domain, 2), CustodyStep.TamperingDecided, CustodyReason.AdministrativeAct, "zqx-decisao/1"),
            (decided.Author, decided.Item, decided.Step, decided.Reason, decided.Reference));
    }
}
