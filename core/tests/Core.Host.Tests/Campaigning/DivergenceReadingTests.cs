using Core.Host.Campaigning;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Tests.Campaigning;

/// <summary>What was written of the two readings of an item reaches the rule of the divergence whole, with what the campaign declared that counts.</summary>
public sealed class DivergenceReadingTests
{
    private static readonly AnnotationReading Reading = new(1, 1, ["zqx-cat-a", "zqx-cat-b"], "zqx-cat-a", false, Axis("baixo"));

    [Fact]
    public void EachPartWrittenIsComparedWhenItCounts()
    {
        var other = new AnnotationReading(2, 2, ["zqx-cat-b", "zqx-cat-c"], "zqx-cat-b", false, Axis("alto"));

        Assert.Equal(["categories", "principal", "axis/zqx-eixo"], DivergenceReading.Compare(Reading, other, categories: true, principal: true, axes: true));
        Assert.Equal(["categories"], DivergenceReading.Compare(Reading, other, categories: true, principal: false, axes: false));
        Assert.Equal(["principal"], DivergenceReading.Compare(Reading, other, categories: false, principal: true, axes: false));
        Assert.Equal(["axis/zqx-eixo"], DivergenceReading.Compare(Reading, other, categories: false, principal: false, axes: true));
    }

    [Fact]
    public void PrincipalOfATieIsNotSetAgainstTheOneChosen()
    {
        var tied = Reading with { Id = 2, AuthorId = 2, Principal = "zqx-cat-b", PrincipalDerived = true };

        Assert.Empty(DivergenceReading.Compare(Reading, tied, categories: true, principal: true, axes: true));
    }

    private static Dictionary<string, string> Axis(string value) => new(StringComparer.Ordinal) { ["zqx-eixo"] = value };
}
