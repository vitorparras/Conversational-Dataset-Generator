using Core.Export.Writing;

namespace Core.Export.Tests.Writing;

/// <summary>The mark of a delivery.</summary>
public sealed class DeliveryMarkTests
{
    [Fact]
    public void MarkIsTwelveConsonantsAndIsNotDrawnTwice()
    {
        var marks = Enumerable.Range(0, 1000).Select(_ => DeliveryMark.Draw()).ToArray();

        Assert.All(marks, mark => Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{12}$", mark));
        Assert.Equal(marks.Length, marks.Distinct().Count());
        Assert.Equal("BCDFGHJKLMNPQRSTVWXZ", string.Concat(marks.SelectMany(mark => mark).Distinct().Order()));
    }
}
