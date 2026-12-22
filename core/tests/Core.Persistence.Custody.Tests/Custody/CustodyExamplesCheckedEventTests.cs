using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of a version of the taxonomy that came back into use with its examples looked for: by the system, about the domain, with the version and the last item seen as the reference.</summary>
public sealed class CustodyExamplesCheckedEventTests
{
    [Theory]
    [InlineData(0, "versao/3/item/0")]
    [InlineData(12, "versao/3/item/12")]
    public void ExamplesCheckedNameTheVersionAndTheLastItem(long lastItem, string reference)
    {
        var looked = CustodyEvent.TaxonomyExamplesChecked(7, 3, lastItem);

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, 7), CustodyStep.TaxonomyExamplesChecked, CustodyReason.AdministrativeAct, reference),
            (looked.Author, looked.Item, looked.Step, looked.Reason, looked.Reference));
    }

    [Theory]
    [InlineData(0, 3, 12, "domainId")]
    [InlineData(7, 0, 12, "versionId")]
    [InlineData(7, 3, -1, "lastItem")]
    public void NumberThatNamesNothingIsRefused(int domain, long version, long lastItem, string named) =>
        Assert.Equal(named, Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.TaxonomyExamplesChecked(domain, version, lastItem)).ParamName);
}
