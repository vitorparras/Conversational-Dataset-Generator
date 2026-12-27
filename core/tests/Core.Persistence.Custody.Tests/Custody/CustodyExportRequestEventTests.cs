using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of a request to export: by the person who asked, about the request, with the reference the draft writes.</summary>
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
}
