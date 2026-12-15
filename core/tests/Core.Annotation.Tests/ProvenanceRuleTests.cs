using Core.Annotation.Suggesting;

namespace Core.Annotation.Tests;

/// <summary>
/// The provenance of a label, derived by comparing what was submitted with what the load served: the same categories with the same principal are accepted, a part in common is
/// corrected, and nothing in common, or nothing served, is created.
/// </summary>
public sealed class ProvenanceRuleTests
{
    private static readonly Suggestion Served = new(["zqx-cat-a", "zqx-cat-b"], "zqx-cat-a");

    [Fact]
    public void SameCategoriesAndPrincipalAreAccepted()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-a", "zqx-cat-b"], "zqx-cat-a"));

        Assert.Equal(Provenance.Accepted, provenance);
    }

    [Fact]
    public void SameCategoriesWithAnotherPrincipalAreCorrected()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-a", "zqx-cat-b"], "zqx-cat-b"));

        Assert.Equal(Provenance.Corrected, provenance);
    }

    [Fact]
    public void ACategoryAddedIsCorrected()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"], "zqx-cat-a"));

        Assert.Equal(Provenance.Corrected, provenance);
    }

    [Fact]
    public void ACategoryRemovedIsCorrected()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-b"], "zqx-cat-b"));

        Assert.Equal(Provenance.Corrected, provenance);
    }

    [Fact]
    public void ACategoryRemovedWithThePrincipalKeptIsCorrected()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-a"], "zqx-cat-a"));

        Assert.Equal(Provenance.Corrected, provenance);
    }

    [Fact]
    public void NothingInCommonIsCreated()
    {
        var provenance = ProvenanceRule.Of(Served, Decided(["zqx-cat-a1"], "zqx-cat-a1"));

        Assert.Equal(Provenance.Created, provenance);
    }

    [Fact]
    public void NothingServedIsCreated()
    {
        var provenance = ProvenanceRule.Of(null, Decided(["zqx-cat-a", "zqx-cat-b"], "zqx-cat-a"));

        Assert.Equal(Provenance.Created, provenance);
    }

    [Fact]
    public void UndecidedIsCreated()
    {
        var provenance = ProvenanceRule.Of(Served, new AnnotationLabel([], null, null, [], "fora-da-taxonomia"));

        Assert.Equal(Provenance.Created, provenance);
    }

    private static AnnotationLabel Decided(IReadOnlyList<string> categories, string principal) => new(categories, principal, false, [], null);
}
