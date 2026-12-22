using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of an example withheld because it occurs in the material: by the system, about the domain, with the row as the reference and nothing of the example nor of the item.</summary>
public sealed class CustodyExampleWithheldEventTests
{
    [Fact]
    public void ExampleWithheldNamesTheDomainAndTheRow()
    {
        var withheld = CustodyEvent.ExampleWithheld(7, 12);

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, 7), CustodyStep.ExampleWithheld, CustodyReason.AdministrativeAct, "exemplo/12"),
            (withheld.Author, withheld.Item, withheld.Step, withheld.Reason, withheld.Reference));
    }

    [Fact]
    public void DomainThatIsNotPositiveIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.ExampleWithheld(0, 12));

    [Fact]
    public void RowThatIsNotPositiveIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.ExampleWithheld(7, 0));
}
