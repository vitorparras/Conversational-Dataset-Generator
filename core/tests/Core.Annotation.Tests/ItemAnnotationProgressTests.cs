namespace Core.Annotation.Tests;

/// <summary>The state of an item among the people it is assigned to: one of two decisions is told apart from none and from closed, and says how many are missing.</summary>
public sealed class ItemAnnotationProgressTests
{
    [Theory]
    [InlineData(0, 0, ItemAnnotationState.NotStarted)]
    [InlineData(0, 2, ItemAnnotationState.NotStarted)]
    [InlineData(1, 1, ItemAnnotationState.Partial)]
    [InlineData(1, 2, ItemAnnotationState.Partial)]
    [InlineData(2, 1, ItemAnnotationState.Partial)]
    [InlineData(1, 0, ItemAnnotationState.Closed)]
    [InlineData(2, 0, ItemAnnotationState.Closed)]
    public void StateFollowsTheDecisionsMadeAndMissing(int made, int missing, ItemAnnotationState state) =>
        Assert.Equal(state, new ItemAnnotationProgress(made, missing).State);

    [Fact]
    public void OneOfTwoSaysHowManyAreMissing()
    {
        var progress = new ItemAnnotationProgress(Made: 1, Missing: 1);

        Assert.Equal((ItemAnnotationState.Partial, 1), (progress.State, progress.Missing));
    }
}
