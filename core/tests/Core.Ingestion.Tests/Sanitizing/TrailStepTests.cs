using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// The edits of one step, read from either side: a span that starts or ends inside a rewrite reaches the start or the end of what it wrote, a span that only meets an edit at its
/// edge moves by it, a span whose code points were all taken away is gone, and only a removal counts as touching a span it overlaps.
/// </summary>
public sealed class TrailStepTests
{
    /// <summary>"q" written in the place of the code points 3 and 4 of a text of ten.</summary>
    private static readonly TrailStep Rewrite = TrailStep.Of(10, [SanitizationEdit.Rewriting(3, 5, "q", Boundaries)]);

    [Theory]
    [InlineData(4, 7, 3, 6)]
    [InlineData(0, 4, 0, 4)]
    [InlineData(0, 3, 0, 3)]
    [InlineData(5, 8, 4, 7)]
    public void CoverLiesWhereTheSpanLiesInTheTextTheStepLeft(int start, int end, int leftStart, int leftEnd)
    {
        var cover = Rewrite.Cover(start, end);

        Assert.True(cover.Exists);
        Assert.Equal((leftStart, leftEnd), (cover.Start, cover.End));
    }

    [Fact]
    public void CoverOfWhatTheStepTookAwayIsGone()
    {
        var takenAway = TrailStep.Of(10, [SanitizationEdit.Rewriting(3, 5, string.Empty, Boundaries)]);

        Assert.False(takenAway.Cover(3, 5).Exists);
    }

    [Fact]
    public void OnlyARemovalThatOverlapsTheSpanRemovesIt()
    {
        var step = TrailStep.Of(
            10,
            [new SanitizationEdit(0, 2, SanitizationMarker.Data), SanitizationEdit.Rewriting(3, 4, "x", Boundaries), new SanitizationEdit(5, 7, SanitizationMarker.Data)]);

        Assert.Equal((true, false, false, false), (step.Removes(0, 2), step.Removes(2, 3), step.Removes(4, 5), step.Removes(3, 4)));
    }
}
