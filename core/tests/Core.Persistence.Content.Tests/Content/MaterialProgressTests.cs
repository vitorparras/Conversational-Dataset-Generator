using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// How far the annotation of a material went: the decisions on its items and the ones on it as a whole counted apart, so that the material with every item decided is not concluded while
/// nobody decided the whole.
/// </summary>
[Trait("Category", "Database")]
public sealed class MaterialProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task LevelsAreCountedApart()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await AssignedAsync(world, "conversation");

        var none = await ProgressAsync(world, batch);
        await DecideWholeAsync(world, world.First, batch);
        await DecideWholeAsync(world, world.First, batch);
        var whole = await ProgressAsync(world, batch);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, items[0]);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.Second, items[0]);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, items[1]);
        var both = await ProgressAsync(world, batch);

        Assert.Equal(new MaterialProgressCounts(Items: 2, ItemsClosed: 0, ItemDecisions: 0, WholeDecisions: 0), none);
        Assert.Equal(new MaterialProgressCounts(Items: 2, ItemsClosed: 0, ItemDecisions: 0, WholeDecisions: 1), whole);
        Assert.Equal(new MaterialProgressCounts(Items: 2, ItemsClosed: 1, ItemDecisions: 3, WholeDecisions: 1), both);
        Assert.Null(await world.Assignments.MaterialProgressAsync(2, batch, Token));
    }

    [DatabaseTheory]
    [InlineData("conversation", 2, 0, MaterialAnnotationState.WholeOpen)]
    [InlineData("conversation", 1, 0, MaterialAnnotationState.WholeOpen)]
    [InlineData("document", 2, 0, MaterialAnnotationState.WholeOpen)]
    [InlineData("document", 1, null, MaterialAnnotationState.Concluded)]
    [InlineData("comment", 2, null, MaterialAnnotationState.Concluded)]
    [InlineData("comment", 1, null, MaterialAnnotationState.Concluded)]
    [InlineData("labeled_sequence", 2, null, MaterialAnnotationState.Concluded)]
    [InlineData("labeled_sequence", 1, null, MaterialAnnotationState.Concluded)]
    public async Task EveryItemDecidedConcludesOnlyTheMaterialNotAnnotatedAsAWhole(string form, int parts, int? whole, MaterialAnnotationState state)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await AssignedAsync(world, form, parts);
        foreach (var item in items)
        {
            _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item);
            _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.Second, item);
        }

        var counts = await ProgressAsync(world, batch);

        Assert.Equal(new MaterialProgressCounts(Items: parts, ItemsClosed: parts, ItemDecisions: 2 * parts, whole), counts);
        Assert.Equal(state, new MaterialAnnotationProgress(counts!.Items, counts.ItemsClosed, counts.ItemDecisions, counts.WholeDecisions).State);

        // The rule of the core and the statement of the database agree on which material is annotated as a whole.
        Assert.Equal(whole is not null, WholeMaterialRule.Admits(form, parts));
    }

    private static async Task<(long Batch, IReadOnlyList<long> Items)> AssignedAsync(AssignmentWorld world, string form, int parts = 2)
    {
        var material = await world.MaterialAsync(form, parts);
        foreach (var item in material.Items)
        {
            _ = await world.AssignAsync(item, world.First);
            _ = await world.AssignAsync(item, world.Second);
        }

        return material;
    }

    private static Task<MaterialProgressCounts?> ProgressAsync(AssignmentWorld world, long batch) => world.Assignments.MaterialProgressAsync(1, batch, Token);

    private static async Task DecideWholeAsync(AssignmentWorld world, long person, long batch)
    {
        var recorded = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, person, item: null) with { BatchId = batch });
        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
    }
}
