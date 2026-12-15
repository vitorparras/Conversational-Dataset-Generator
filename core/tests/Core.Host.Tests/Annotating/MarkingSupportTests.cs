using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotating;

/// <summary>What is kept as the support when the page sends only the pieces of the block it shows: the limits come from what the server cut, and what is out of the block stays as it was.</summary>
public sealed class MarkingSupportTests
{
    private static readonly AnnotationSupport[] First = [new(7, 0, 0, 20, 3), new(7, 1, 0, 9, 3), new(7, 2, 10, 20, 3)];

    private static readonly AnnotationSupport Elsewhere = new(9, 1, 0, 4, 5);

    [Fact]
    public void MarkOfTheBlockShownTakesItsLimitsFromTheCutOfTheServer()
    {
        var kept = MarkingSupport.Merged(null, Shown(First), new([7], ["7:2"], null));

        Assert.Equal(AnnotationSupport.LinesOf([First[2]]), kept);
    }

    [Fact]
    public void MarkOfABlockNotShownStaysAndTheOneUnmarkedLeaves()
    {
        var before = AnnotationSupport.LinesOf([First[1], Elsewhere]);

        Assert.Equal(AnnotationSupport.LinesOf([First[2], Elsewhere]), MarkingSupport.Merged(before, Shown(First), new([7], ["7:2"], null)));
        Assert.Equal(AnnotationSupport.LinesOf([Elsewhere]), MarkingSupport.Merged(before, Shown(First), new([7], [], null)));
        Assert.Equal(before, MarkingSupport.Merged(before, Shown(First), new([], [], null)));
    }

    [Theory]
    [InlineData("7:3")]
    [InlineData("8:0")]
    [InlineData("zqx")]
    public void PieceTheServerDidNotCutIsNotKept(string sent) => Assert.Null(MarkingSupport.Merged(null, Shown(First), new([7, 8], [sent], null)));

    [Fact]
    public void RemovedPieceLeavesEvenWhileItsBoxIsMarked()
    {
        var before = AnnotationSupport.LinesOf([First[1], Elsewhere]);

        Assert.Equal(AnnotationSupport.LinesOf([Elsewhere]), MarkingSupport.Merged(before, Shown(First), new([7], ["7:1"], "7:1")));
        Assert.Equal(AnnotationSupport.LinesOf([First[1]]), MarkingSupport.Merged(before, Shown(First), new([], [], "9:1")));
    }

    [Fact]
    public void PieceOfATextChangedSinceStaysUntilItIsRemovedOrMarkedAgain()
    {
        var before = First[1] with { Clearance = 2 };

        Assert.Equal(AnnotationSupport.LinesOf([before]), MarkingSupport.Merged(AnnotationSupport.LinesOf([before]), Shown(First), new([7], [], null)));
        Assert.Equal(AnnotationSupport.LinesOf([First[1]]), MarkingSupport.Merged(AnnotationSupport.LinesOf([before]), Shown(First), new([7], ["7:1"], null)));
    }

    [Fact]
    public void CutLostInARestartKeepsWhatIsStillMarkedAndLeavesOutWhatIsNot()
    {
        var before = AnnotationSupport.LinesOf([First[1], First[2]]);

        Assert.Equal(AnnotationSupport.LinesOf([First[2]]), MarkingSupport.Merged(before, null, new([7], ["7:2"], null)));
    }

    private static ReadItems Shown(params AnnotationSupport[] pieces)
    {
        var read = new ReadItems();
        read.Show(pieces[0].ItemId, pieces);
        return read;
    }
}
