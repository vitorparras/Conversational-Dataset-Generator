using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of a request to export and of the decision on it: by who asked or decided, about the request, with the reference given.</summary>
public sealed class CustodyExportRequestEventTests
{
    [Fact]
    public void RequestNamesThePersonTheRequestAndTheReferenceGiven()
    {
        var requested = CustodyEvent.ExportRequested(3, 5, "campanha=7;itens=1;fora=0");

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.ExportRequest, 5), CustodyStep.ExportRequested, CustodyReason.AdministrativeAct, "campanha=7;itens=1;fora=0"),
            (requested.Author, requested.Item, requested.Step, requested.Reason, requested.Reference));
    }

    [Theory]
    [InlineData(true, CustodyStep.ExportApproved)]
    [InlineData(false, CustodyStep.ExportRefused)]
    public void DecisionNamesWhoDecidedTheRequestAndTheReferenceGiven(bool approved, CustodyStep step)
    {
        var decided = CustodyEvent.ExportDecided(4, 5, approved, "campanha=7;pediu=3");

        Assert.Equal(
            (CustodyAuthor.Person(4), new CustodyItem(CustodyItemKind.ExportRequest, 5), step, CustodyReason.AdministrativeAct, "campanha=7;pediu=3"),
            (decided.Author, decided.Item, decided.Step, decided.Reason, decided.Reference));
    }

    [Theory]
    [InlineData(true, CustodyStep.ExportProduced)]
    [InlineData(false, CustodyStep.ExportBlocked)]
    public void EndOfAProductionIsOfTheSystemAboutTheRequestWithTheReferenceGiven(bool produced, CustodyStep step)
    {
        var ended = CustodyEvent.ExportRunEnded(5, produced, "producao=9");

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.ExportRequest, 5), step, CustodyReason.AdministrativeAct, "producao=9"),
            (ended.Author, ended.Item, ended.Step, ended.Reason, ended.Reference));
    }

    [Fact]
    public void ReleaseIsOfThePersonAboutTheRequestWithTheReferenceGiven()
    {
        var released = CustodyEvent.ExportReleased(4, 5, "achado=9;motivo=amount");

        Assert.Equal(
            (CustodyAuthor.Person(4), new CustodyItem(CustodyItemKind.ExportRequest, 5), CustodyStep.ExportReleased, CustodyReason.AdministrativeAct, "achado=9;motivo=amount"),
            (released.Author, released.Item, released.Step, released.Reason, released.Reference));
    }

    [Fact]
    public void DeliveryIsOfThePersonAboutTheRequestWithTheReferenceGiven()
    {
        var delivered = CustodyEvent.ExportDelivered(4, 5, "entrega=9;producao=8");

        Assert.Equal(
            (CustodyAuthor.Person(4), new CustodyItem(CustodyItemKind.ExportRequest, 5), CustodyStep.ExportDelivered, CustodyReason.AdministrativeAct, "entrega=9;producao=8"),
            (delivered.Author, delivered.Item, delivered.Step, delivered.Reason, delivered.Reference));
    }
}
