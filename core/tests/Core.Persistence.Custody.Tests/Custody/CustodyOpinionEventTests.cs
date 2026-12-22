using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of an opinion on the set of a campaign: by the person who evaluates, about the opinion, naming the grant and never the answer.</summary>
public sealed class CustodyOpinionEventTests
{
    [Fact]
    public void OpinionNamesThePersonTheOpinionAndTheGrantAndNothingElse()
    {
        var issued = CustodyEvent.OpinionIssued(3, 5, 7);

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.ReadinessOpinion, 5), CustodyStep.OpinionIssued, CustodyReason.AdministrativeAct, "concessao/7"),
            (issued.Author, issued.Item, issued.Step, issued.Reason, issued.Reference));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void OpinionWithoutAGrantIsNoEvent(long grant) =>
        Assert.Equal("grantId", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.OpinionIssued(3, 5, grant)).ParamName);
}
