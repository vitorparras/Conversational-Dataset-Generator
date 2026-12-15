namespace Core.Annotation.Tests;

/// <summary>The state of a material: its items and the whole are counted apart, and every item decided is not the material concluded.</summary>
public sealed class MaterialAnnotationProgressTests
{
    [Theory]
    [InlineData(0, 0, 0, MaterialAnnotationState.NotStarted)]
    [InlineData(0, 0, null, MaterialAnnotationState.NotStarted)]
    [InlineData(1, 2, 0, MaterialAnnotationState.Partial)]
    [InlineData(0, 0, 1, MaterialAnnotationState.Partial)]
    [InlineData(2, 3, 1, MaterialAnnotationState.Partial)]
    [InlineData(3, 3, 0, MaterialAnnotationState.WholeOpen)]
    [InlineData(3, 3, 1, MaterialAnnotationState.Concluded)]
    [InlineData(3, 3, null, MaterialAnnotationState.Concluded)]
    public void StateTellsTheItemsFromTheWhole(int closed, int decisions, int? whole, MaterialAnnotationState state) =>
        Assert.Equal(state, new MaterialAnnotationProgress(Items: 3, closed, decisions, whole).State);
}
