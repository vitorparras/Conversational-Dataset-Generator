using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of a change of the taxonomy declared by a new version: by the system, about the domain, with the kind of the change and the category as the reference.</summary>
public sealed class CustodyTaxonomyEventTests
{
    [Fact]
    public void DeclaredChangeNamesTheDomainTheKindAndTheCategory()
    {
        var declared = CustodyEvent.TaxonomyChangeDeclared(7, "removed/zqx-cat-a");

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, 7), CustodyStep.TaxonomyChangeDeclared, CustodyReason.AdministrativeAct, "removed/zqx-cat-a"),
            (declared.Author, declared.Item, declared.Step, declared.Reason, declared.Reference));
    }

    [Fact]
    public void DomainThatIsNotPositiveIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.TaxonomyChangeDeclared(0, "removed/zqx-cat-a"));
}
