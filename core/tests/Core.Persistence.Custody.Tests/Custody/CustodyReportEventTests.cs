using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of a report of personal data: by the person, about the report, with the item as the reference and nothing of the span nor of the motive.</summary>
public sealed class CustodyReportEventTests
{
    private static readonly CustodyItem Report = new(CustodyItemKind.Report, 5);

    [Fact]
    public void ReportAndItsDecisionNameTheReportAndTheItem()
    {
        var recorded = CustodyEvent.ReportRecorded(3, 5, 9);
        var rejected = CustodyEvent.ReportRejected(4, 5, 9);
        var confirmed = CustodyEvent.ReportConfirmed(4, 5, 9);

        Assert.Equal(
            (CustodyAuthor.Person(3), Report, CustodyStep.ReportRecorded, CustodyReason.AdministrativeAct, "item/9"),
            (recorded.Author, recorded.Item, recorded.Step, recorded.Reason, recorded.Reference));
        Assert.Equal(
            (CustodyAuthor.Person(4), Report, CustodyStep.ReportRejected, CustodyReason.AdministrativeAct, "item/9"),
            (rejected.Author, rejected.Item, rejected.Step, rejected.Reason, rejected.Reference));
        Assert.Equal(
            (CustodyAuthor.Person(4), Report, CustodyStep.ReportConfirmed, CustodyReason.AdministrativeAct, "item/9"),
            (confirmed.Author, confirmed.Item, confirmed.Step, confirmed.Reason, confirmed.Reference));
    }
}
