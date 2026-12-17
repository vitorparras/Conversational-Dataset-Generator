using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Tests.Annotation;

/// <summary>What two pages of the item marked, joined: what a page changed goes over what stands, and what it did not change stays.</summary>
public sealed class MarkingJoinTests
{
    private static readonly MarkingForm.Marked Standing =
        Marked(["zqx-b", "zqx-c"], "zqx-b", ("zqx-eixo", "zqx-dois"), ("zqx-outro", "zqx-um")) with { Undecided = true, Reason = "zqx-motivo", Whole = true, Support = "7 0 0 4 1" };

    [Fact]
    public void PageThatChangedNothingLeavesWhatStands()
    {
        var page = Marked(["zqx-a"], "zqx-a", ("zqx-eixo", "zqx-um"));

        var joined = MarkingJoin.Of(page, page, Standing);

        Assert.True(MarkingJoin.Same(Standing, joined));
        Assert.Equal(Standing.Support, joined.Support);
    }

    [Fact]
    public void CategoryMarkedEntersAndTheOneUnmarkedLeaves()
    {
        var joined = MarkingJoin.Of(Marked(["zqx-b"], null), Marked(["zqx-a"], null), Standing);

        Assert.Equal(["zqx-a", "zqx-c"], joined.Choices.Order());
    }

    [Fact]
    public void EachChoiceThePageChangedTakesThePlaceOfTheOneThatStands()
    {
        var before = Marked([], "zqx-a", ("zqx-eixo", "zqx-um")) with { Undecided = true, Reason = "zqx-motivo", Whole = true };
        var sent = Marked([], "zqx-c", ("zqx-eixo", "zqx-tres"), ("zqx-novo", "zqx-um")) with { Reason = "zqx-segundo" };

        var joined = MarkingJoin.Of(before, sent, Standing);

        var expected = Marked(Standing.Choices, "zqx-c", ("zqx-eixo", "zqx-tres"), ("zqx-outro", "zqx-um"), ("zqx-novo", "zqx-um")) with { Reason = "zqx-segundo" };
        Assert.True(MarkingJoin.Same(expected, joined));
    }

    [Fact]
    public void AxisThePageClearedLeaves()
    {
        var joined = MarkingJoin.Of(Marked([], null, ("zqx-eixo", "zqx-dois")), Marked([], null), Standing);

        Assert.Equal(["zqx-outro"], joined.Axes.Keys);
    }

    [Fact]
    public void SameTakesTheMarksInAnyOrderAndSeesEachDifference()
    {
        Assert.True(MarkingJoin.Same(Standing, Standing with { Choices = ["zqx-c", "zqx-b"], Support = null }));
        Assert.All(
            [
                Standing with { Choices = ["zqx-b"] },
                Standing with { Principal = "zqx-c" },
                Standing with { Undecided = false },
                Standing with { Reason = null },
                Standing with { Whole = false },
                Standing with { Axes = Axes(("zqx-eixo", "zqx-dois")) },
                Standing with { Axes = Axes(("zqx-eixo", "zqx-um"), ("zqx-outro", "zqx-um")) },
            ],
            other => Assert.Equal((false, false), (MarkingJoin.Same(Standing, other), MarkingJoin.Same(other, Standing))));
    }

    private static MarkingForm.Marked Marked(IReadOnlyList<string> choices, string? principal, params (string Axis, string Value)[] axes) => new(choices, principal, Axes(axes));

    private static Dictionary<string, string> Axes(params (string Axis, string Value)[] axes) => axes.ToDictionary(axis => axis.Axis, axis => axis.Value, StringComparer.Ordinal);
}
