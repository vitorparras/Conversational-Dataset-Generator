using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of a campaign: by the person of the curation, about the campaign, with nothing of what was declared.</summary>
public sealed class CustodyCampaignEventTests
{
    private static readonly CustodyItem Campaign = new(CustodyItemKind.Campaign, 5);

    [Fact]
    public void OpeningAndClosingNameThePersonAndTheCampaignAndNothingElse()
    {
        var opened = CustodyEvent.CampaignOpened(3, 5);
        var closed = CustodyEvent.CampaignClosed(4, 5);

        Assert.Equal(
            (CustodyAuthor.Person(3), Campaign, CustodyStep.CampaignOpened, CustodyReason.AdministrativeAct, null),
            (opened.Author, opened.Item, opened.Step, opened.Reason, opened.Reference));
        Assert.Equal(
            (CustodyAuthor.Person(4), Campaign, CustodyStep.CampaignClosed, CustodyReason.AdministrativeAct, null),
            (closed.Author, closed.Item, closed.Step, closed.Reason, closed.Reference));
    }

    [Fact]
    public void RedistributionNamesThePersonAndTheCampaignAndNothingElse()
    {
        var redistributed = CustodyEvent.CampaignRedistributed(3, 5);

        Assert.Equal(
            (CustodyAuthor.Person(3), Campaign, CustodyStep.CampaignRedistributed, CustodyReason.AdministrativeAct, null),
            (redistributed.Author, redistributed.Item, redistributed.Step, redistributed.Reason, redistributed.Reference));
    }

    [Fact]
    public void LookupNamesWhoAskedAndWhoTheCodeIsOfByTheIdentifier()
    {
        var read = CustodyEvent.CampaignLabelRead(3, 5, 8);

        Assert.Equal(
            (CustodyAuthor.Person(3), Campaign, CustodyStep.CampaignLabelRead, CustodyReason.AdministrativeAct, "pessoa/8"),
            (read.Author, read.Item, read.Step, read.Reason, read.Reference));
    }
}
