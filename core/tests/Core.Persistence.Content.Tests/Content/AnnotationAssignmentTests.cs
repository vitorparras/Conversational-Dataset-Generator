using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// An annotation is written only while its target is assigned to its author, judged in the transaction that writes it: an item, or a conversation by at least one of its items. A removal
/// that commits while the annotation is being written leaves nothing of the annotation, a broken chain lets neither of the two be written, and an assignment undone at its commit is not told as made.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationAssignmentTests
{
    private const string Written = "SELECT (SELECT count(*) FROM content.annotation) + (SELECT count(*) FROM public.custody_event WHERE step = 'annotation_recorded')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemAssignedToAnotherIsNotAnnotated()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.Second);

        var refused = await RecordAsync(world, OfItem(world, item));
        var recorded = await RecordAsync(world, OfItem(world, item) with { AuthorId = world.Second });

        Assert.Equal((AnnotationOutcome.ItemNotFound, AnnotationOutcome.Recorded), (refused.Outcome, recorded.Outcome));
        Assert.Equal(2L, await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Written));
    }

    [DatabaseFact]
    public async Task ConversationWithNoItemOfThePersonIsNotAnnotated()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, item) = await world.ConversationAsync();
        _ = await world.AssignAsync(item, world.Second);
        _ = await world.AssignAsync((await world.ConversationAsync()).Item, world.First);
        var annotations = new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);

        var reached = (await annotations.ReachesConversationAsync(world.First, 1, batch, Token), await annotations.ReachesConversationAsync(world.Second, 1, batch, Token));
        var refused = await RecordAsync(world, OfConversation(world, batch));
        var recorded = await RecordAsync(world, OfConversation(world, batch) with { AuthorId = world.Second });

        Assert.Equal((false, true), reached);
        Assert.Equal((AnnotationOutcome.ItemNotFound, AnnotationOutcome.Recorded), (refused.Outcome, recorded.Outcome));
        Assert.Equal(2L, await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Written));
    }

    [DatabaseFact]
    public async Task RemovalMetWhileTheItemIsAnnotatedLeavesNoAnnotation()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        var assigned = await world.AssignAsync(item, world.First);

        var met = await world.WhileRemovedAsync(item, world.First, () => RecordAsync(world, OfItem(world, item)));

        Assert.Equal((AssignmentOutcome.Assigned, AnnotationOutcome.ItemNotFound), (assigned.Outcome, met.Outcome));
        Assert.Equal(0L, await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Written));
    }

    [DatabaseFact]
    public async Task RemovalMetWhileTheConversationIsAnnotatedLeavesNoAnnotation()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, item) = await world.ConversationAsync();
        var assigned = await world.AssignAsync(item, world.First);

        var met = await world.WhileRemovedAsync(item, world.First, () => RecordAsync(world, OfConversation(world, batch)));

        Assert.Equal((AssignmentOutcome.Assigned, AnnotationOutcome.ItemNotFound), (assigned.Outcome, met.Outcome));
        Assert.Equal(0L, await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Written));
    }

    [DatabaseFact]
    public async Task BrokenChainRecordsNeitherTheAnnotationNorTheAssignment()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        await world.Content.BreakTheChainAsync();

        var annotated = await RecordAsync(world, OfItem(world, item));
        var assigned = await world.AssignAsync(item, world.Second);

        Assert.Equal((AnnotationOutcome.NotRecorded, CustodyOutcome.ChainBroken), (annotated.Outcome, annotated.Refusal?.Outcome));
        Assert.Equal((AssignmentOutcome.NotRecorded, CustodyOutcome.ChainBroken), (assigned.Outcome, assigned.Refusal?.Outcome));
        Assert.Equal(0L, await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Written));
        Assert.Empty(await world.MineAsync(world.Second));
    }

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task AssignmentTheChainRefusesAtTheCommitIsNotRecorded(string sqlState, CustodyOutcome refusal)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.Content.AsSuperuserAsync(RefusedAtTheCommit(sqlState));

        var assigned = await world.AssignAsync(item, world.First);

        Assert.Equal((AssignmentOutcome.NotRecorded, refusal), (assigned.Outcome, assigned.Refusal?.Outcome));
        Assert.Empty(await world.MineAsync(world.First));
    }

    [DatabaseFact]
    public async Task AssignmentTheDatabaseRefusesForAnotherReasonIsNotToldAsABrokenChain()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.Content.AsSuperuserAsync(RefusedAtTheCommit(PostgresErrorCodes.CheckViolation));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AssignAsync(item, world.First));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Empty(await world.MineAsync(world.First));
    }

    private static string RefusedAtTheCommit(string sqlState) =>
        "CREATE FUNCTION public.zqx_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '{sqlState}'; END $f$; "
        + "CREATE CONSTRAINT TRIGGER zqx_refuses AFTER INSERT ON public.custody_event DEFERRABLE INITIALLY DEFERRED "
        + "FOR EACH ROW WHEN (NEW.step = 'assignment_made') EXECUTE FUNCTION public.zqx_refuses()";

    private static Task<AnnotationResult> RecordAsync(AssignmentWorld world, AnnotationRow row) => SeededAnnotations.TryRecordAsync(world.Content.DataSource, row);

    private static AnnotationRow OfItem(AssignmentWorld world, long item) => SeededAnnotations.Row(1, world.First, item);

    private static AnnotationRow OfConversation(AssignmentWorld world, long batch) => SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch };
}
