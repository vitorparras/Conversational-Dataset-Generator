using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;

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

    // The piece 1 stands marked by another page, and this one shows the box of it as it was.
    [Fact]
    public void OnlyThePieceThePageChangedChangesWhatStands()
    {
        var standing = AnnotationSupport.LinesOf([First[0], First[1], Elsewhere]);

        Assert.Equal(AnnotationSupport.LinesOf([First[0], First[1], First[2], Elsewhere]), Merged(["7:0", "7:2"]));
        Assert.Equal(AnnotationSupport.LinesOf([First[1], Elsewhere]), Merged([]));
        Assert.Equal(standing, Merged(["7:0"]));

        string? Merged(HashSet<string> marked) => MarkingSupport.Merged(standing, Shown(First), new([7], marked, null) { Before = [First[0]] });
    }

    // The page showed the piece 0 marked, and another unmarked it since.
    [Fact]
    public void PieceAnotherPageUnmarkedDoesNotComeBack() => Assert.Null(MarkingSupport.Merged(null, Shown(First), new([7], ["7:0"], null) { Before = [First[0]] }));

    [Fact]
    public void PiecesAreTheSameWhateverTheTextTheyWereMarkedOver()
    {
        var one = AnnotationSupport.LinesOf([First[1], Elsewhere]);

        Assert.True(MarkingSupport.SamePieces(one, AnnotationSupport.LinesOf([Elsewhere, First[1] with { Clearance = 4 }])));
        Assert.True(MarkingSupport.SamePieces(null, null));
        Assert.False(MarkingSupport.SamePieces(one, AnnotationSupport.LinesOf([First[1]])));
    }

    [Fact]
    public void BlockShownPutsTheMarksOfTheDraftInWhatThePageShows()
    {
        var draft = AnnotationSupport.LinesOf([First[1], new(9, 2, 5, 8, 5)]);
        var showed = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-a", Support = AnnotationSupport.LinesOf([First[0], Elsewhere]) };
        var form = new MarkingForm.View(7, new Taxonomy("zqx-versao", [], [], []), "zqx-abertura") { Given = MarkingForm.Marked.Nothing with { Support = draft } };
        form.Read.Shows(showed);

        MarkingSupport.Show(form, new Dictionary<long, long?> { [7] = null }, new Dictionary<long, ContentReadResult>());

        Assert.Equal(showed with { Support = AnnotationSupport.LinesOf([First[1], Elsewhere]) }, form.Read.Of(false).Showed);
        Assert.Equal(MarkingForm.Marked.Nothing, form.Read.Of(true).Showed);
    }

    // The page was at the other level meanwhile, where it marked one piece and unmarked another.
    [Fact]
    public void SupportChangedAtTheOtherLevelGoesWithThePageToTheOneItTakes()
    {
        var kept = AnnotationSupport.LinesOf([First[0], First[1]]);
        var (before, now) = (Supported(First[0]), Supported(Elsewhere));

        Assert.Equal(AnnotationSupport.LinesOf([First[1], Elsewhere]), MarkingSupport.Carried(kept, before, now));
        Assert.Equal(AnnotationSupport.LinesOf([Elsewhere]), MarkingSupport.Carried(null, null, now));
        Assert.Equal(kept, MarkingSupport.Carried(kept, before, before));
        Assert.Null(MarkingSupport.Carried(null, before, before));

        static MarkingForm.Marked Supported(AnnotationSupport piece) => MarkingForm.Marked.Nothing with { Support = AnnotationSupport.LinesOf([piece]) };
    }

    private static ReadItems Shown(params AnnotationSupport[] pieces)
    {
        var read = new ReadItems();
        read.Show(pieces[0].ItemId, pieces);
        return read;
    }
}
