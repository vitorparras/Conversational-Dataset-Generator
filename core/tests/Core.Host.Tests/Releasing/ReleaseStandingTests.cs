using Core.Export;
using Core.Host.Releasing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Tests.Releasing;

/// <summary>An item whose arbitration chose a reading that did not decide is undecidable in the set, for the reason it has in the opinion.</summary>
public sealed class ReleaseStandingTests
{
    private const string Strict = "zqx_restrita";
    private const string Open = "zqx_aberta";
    private const string CategoryA = "zqx-cat-a";
    private const string CategoryB = "zqx-cat-b";
    private const string Reason = "zqx-motivo";
    private const string Told = "reason:" + Reason;

    private static readonly ExportFloors Loose = new(1, 1, 9);

    [Fact]
    public void ItemWhoseChosenReadingDidNotDecideIsUndecidableForTheReasonOfThatReading()
    {
        var selection = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), Arbitrated(3, Reason, CategoryB));

        Assert.Equal(["ZQX1", "ZQX2"], selection.Items);
        Assert.Equal(["ZQX3"], selection.Undecidable);
        Assert.Equal([new ExportCount(Told, 1)], selection.LeftOut);
        Assert.Equal([new ExportCount(CategoryA, 1), new ExportCount(CategoryB, 1)], selection.Categories);
    }

    [Fact]
    public void ItemWhoseChosenReadingDecidedLeavesUnderItsCategory()
    {
        var selection = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), Arbitrated(3, null, CategoryB));

        Assert.Equal(["ZQX1", "ZQX2", "ZQX3"], selection.Items);
        Assert.Empty(selection.Undecidable);
        Assert.Empty(selection.LeftOut);
        Assert.Equal([new ExportCount(CategoryA, 1), new ExportCount(CategoryB, 2)], selection.Categories);
    }

    [Theory]
    [InlineData(4, 1, 9, ExportRefusalKind.TooFewItems)]
    [InlineData(1, 2, 9, ExportRefusalKind.TooFewInCategory)]
    [InlineData(1, 1, 1, ExportRefusalKind.TooUneven)]
    public void ItDoesNotCompleteALimit(int items, int perCategory, int ratio, ExportRefusalKind expected)
    {
        var floors = new ExportFloors(items, perCategory, ratio);
        ExportedItem[] settled = [Settled(1, CategoryA), Settled(2, CategoryA), Settled(3, CategoryB)];

        Assert.DoesNotContain(expected, KindsOf(Of(floors, [.. settled, Arbitrated(4, null, CategoryB)])));
        Assert.Contains(expected, KindsOf(Of(floors, [.. settled, Arbitrated(4, Reason, CategoryB)])));
    }

    [Fact]
    public void ItsConditionBindsTheSet()
    {
        var selection = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), Arbitrated(3, Reason) with { Condition = Strict });

        Assert.Equal(Strict, selection.Condition);
    }

    [Fact]
    public void ItsReasonGivesWayToTheOneOfTheTextItLost()
    {
        var kept = Arbitrated(3, Reason);
        var selection = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), kept with { Standing = kept.Standing with { Emptied = true } });

        Assert.Empty(selection.Undecidable);
        Assert.Equal([new ExportCount(ExportItem.Emptied, 1)], selection.LeftOut);
    }

    [Fact]
    public void ApprovedSetThatHadItIsAnotherAndTheDifferenceIsNamed()
    {
        var approved = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), Arbitrated(3, null, CategoryB));
        var now = Of(Loose, Settled(1, CategoryA), Settled(2, CategoryB), Arbitrated(3, Reason));

        Assert.NotEqual(approved.Digest, now.Digest);
        Assert.Equal(
            [new(ExportComparison.Items, 3, 2), new(ExportComparison.Undecidable, 0, 1), new(Told, 0, 1), new(CategoryB, 2, 1)],
            ExportComparison.Of(approved, now));
    }

    private static IEnumerable<ExportRefusalKind> KindsOf(ExportSelection selection) => selection.Refusals.Select(refusal => refusal.Kind);

    private static ExportSelection Of(ExportFloors floors, params ExportedItem[] items)
    {
        var version = new ExportedVersion("ensaio-1", [KeyValuePair.Create<string, string?>(CategoryA, "1"), KeyValuePair.Create<string, string?>(CategoryB, "2")], []) { HasText = true };
        var facts = new ExportFacts("zqx-dominio-1", version.Name, 0, 0) { Versions = [version], Items = items };
        return ExportRule.Of(ReleaseStanding.Of(facts, ShiftStanding.Kept, []), new ExportRequest(Strict, LeavesOut: false), [Strict, Open], floors);
    }

    private static ExportedItem Settled(int number, string category) => ItemOf(new StandingItem(number, 1, 1) { Decided = true }, category);

    /// <summary>An item two people read apart, one deciding and the other not, with the reading the arbitration chose.</summary>
    private static ExportedItem Arbitrated(int number, string? reason, params string[] categories) =>
        ItemOf(new StandingItem(number, 2, 2) { Diverged = true, Chosen = reason is null, Decided = true, Reasons = reason is null ? [] : [reason] }, categories);

    private static ExportedItem ItemOf(StandingItem standing, params string[] categories) => new(standing, $"ZQX{standing.Id}", Open)
    {
        TextDigest = $"texto-{standing.Id}",
        ReadingsDigest = $"leituras-{standing.Id}",
        Categories = categories,
        Labels = [CategoryA, CategoryB],
    };
}
