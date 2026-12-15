using System.Globalization;
using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The drafts of the annotation: one for each person and item, which nobody else reaches, gone when the annotation is recorded or when its term passes, and never counted as a decision.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationDraftsTests
{
    private const string Count = "SELECT count(*) FROM content.annotation_draft";

    private static readonly AnnotationDraft Decided =
        new() { Categories = "zqx-cat-a\nzqx-cat-b", Principal = "zqx-cat-b", AxisValues = "zqx-eixo/alto", Support = "7:1:0:6:3\n7:2:7:10:3" };

    private static readonly AnnotationDraft NotDecided = new() { Undecided = true, Reason = "contexto-insuficiente", Categories = "zqx-cat-a", PrincipalTied = true };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DraftIsPerPersonAndTarget()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, other) = (await AssignedAsync(world), await AssignedAsync(world));
        var drafts = Lasting(world);

        _ = await drafts.KeepAsync(1, world.First, item, new AnnotationDraft(), Token);
        var outcome = await drafts.KeepAsync(1, world.First, item, Decided, Token);
        _ = await drafts.KeepAsync(1, world.Second, item, NotDecided, Token);

        Assert.Equal(DraftOutcome.Kept, outcome);
        Assert.Equal((Decided, NotDecided), (await ReadAsync(drafts, world.First, item), await ReadAsync(drafts, world.Second, item)));
        Assert.Null(await ReadAsync(drafts, world.First, other));
        Assert.Equal(2L, await StoredAsync(world));
    }

    [DatabaseFact]
    public async Task DraftIsReachedByWhoMarkedAloneAndWrittenInNoOtherName()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);

        var seen = new List<object?>();
        foreach (var actor in new[]
        {
            ContentActor.Person(world.First), ContentActor.Person(world.Second), ContentActor.Person(world.Arbiter), ContentActor.Person(world.Curator), ContentActor.Of(SystemWork.Copy),
        })
        {
            seen.Add(await world.AsAsync(actor, Count));
        }

        Assert.Equal([1L, 0L, 0L, 0L, 0L], seen.Cast<long>());
        var forged = Insert(world.First, item, "undecided, principal_tied", "false, false");
        Assert.Equal($"{PostgresErrorCodes.InsufficientPrivilege}:", await world.RefusalAsync(ContentActor.Person(world.Second), forged));
        Assert.Equal($"{PostgresErrorCodes.InsufficientPrivilege}:", await world.RefusalAsync(ContentActor.Of(SystemWork.DraftDiscard), forged));
    }

    [DatabaseFact]
    public async Task DraftOfAnItemThePersonDoesNotHaveIsNotKept()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.Second);
        var drafts = Lasting(world);

        var outcomes = new[]
        {
            await drafts.KeepAsync(1, world.First, item, Decided, Token), await drafts.KeepAsync(1, world.First, item + 1000, Decided, Token),
            await drafts.KeepAsync(2, world.Second, item, Decided, Token),
        };

        Assert.Equal([DraftOutcome.NotAssigned, DraftOutcome.NotAssigned, DraftOutcome.NotAssigned], outcomes);
        Assert.Equal(0L, await StoredAsync(world));
    }

    [DatabaseFact]
    public async Task DraftDoesNotComeBackWhenTheItemIsGivenAgain()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var drafts = Lasting(world);
        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);

        _ = await world.RemoveAsync(item, world.First);
        var removed = await ReadAsync(drafts, world.First, item);
        _ = await world.AssignAsync(item, world.First);

        Assert.Equal((null, null), (removed, await ReadAsync(drafts, world.First, item)));
    }

    [DatabaseFact]
    public async Task ExpiredDraftLeavesNothing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var (lasting, expired) = (Lasting(world), new AnnotationDrafts(world.Content.DataSource, TimeSpan.FromMicroseconds(1)));
        _ = await lasting.KeepAsync(1, world.First, item, Decided, Token);

        await lasting.DiscardExpiredAsync(Token);
        Assert.Equal((Decided, null), (await ReadAsync(lasting, world.First, item), await ReadAsync(expired, world.First, item)));
        await expired.DiscardExpiredAsync(Token);

        Assert.Equal(0L, await StoredAsync(world));
        Assert.Null(await ReadAsync(lasting, world.First, item));
    }

    [DatabaseFact]
    public async Task ChangeCountsTheTermOfTheDraftAgain()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var drafts = Lasting(world);
        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);
        var first = await drafts.OfAsync(1, world.First, item, Token);

        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);

        Assert.True((await drafts.OfAsync(1, world.First, item, Token))!.SavedAt > first!.SavedAt);
    }

    [DatabaseFact]
    public async Task DraftCountsInNoProgressNorState()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        _ = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);

        var progress = await world.Assignments.ProgressAsync(1, item, Token);
        Assert.Equal((ItemAnnotationState.NotStarted, 0, 2), (new ItemAnnotationProgress(progress!.Made, progress.Missing).State, progress.Made, progress.Missing));
        Assert.Equal($"{item}", await world.MineAsync(world.First));
        Assert.Equal(0L, await world.AsAsync(ContentActor.Person(world.First), "SELECT count(*) FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task RecordingRemovesTheDraft()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, other) = (await AssignedAsync(world), await AssignedAsync(world));
        var drafts = Lasting(world);
        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);
        _ = await drafts.KeepAsync(1, world.First, other, Decided, Token);
        _ = await drafts.KeepAsync(1, world.Second, item, NotDecided, Token);

        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item);

        Assert.Null(await ReadAsync(drafts, world.First, item));
        Assert.Equal((Decided, NotDecided), (await ReadAsync(drafts, world.First, other), await ReadAsync(drafts, world.Second, item)));
        Assert.Equal(2L, await StoredAsync(world));
    }

    [DatabaseFact]
    public async Task RecordingTheWholeRemovesItsDraftsAndNoneOfAnItem()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 3);
        var elsewhere = await AssignedAsync(world);
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
            _ = await world.AssignAsync(item, world.Second);
        }

        var (ofWhole, drafts) = (Decided with { Whole = true }, Lasting(world));
        _ = await drafts.KeepAsync(1, world.First, items[0], ofWhole, Token);
        _ = await drafts.KeepAsync(1, world.First, items[1], Decided, Token);
        _ = await drafts.KeepAsync(1, world.First, items[2], Decided, Token);
        _ = await drafts.KeepAsync(1, world.First, items[2], ofWhole, Token);
        _ = await drafts.KeepAsync(1, world.First, elsewhere, ofWhole, Token);
        _ = await drafts.KeepAsync(1, world.Second, items[0], ofWhole, Token);

        var recorded = await SeededAnnotations.TryRecordAsync(
            world.Content.DataSource, SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch });

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal((null, Decided, null), (await ReadAsync(drafts, world.First, items[0]), await ReadAsync(drafts, world.First, items[1]), await ReadAsync(drafts, world.First, items[2])));
        Assert.Equal((ofWhole, ofWhole), (await ReadAsync(drafts, world.First, elsewhere), await ReadAsync(drafts, world.Second, items[0])));
    }

    [DatabaseFact]
    public async Task BrokenChainKeepsNoDraft()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        await world.Content.BreakTheChainAsync();

        var outcome = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);

        Assert.Equal((DraftOutcome.ChainBroken, 0L), (outcome, await StoredAsync(world)));
    }

    [DatabaseTheory]
    [InlineData("undecided_reason", "'Um motivo'", "reason_form")]
    [InlineData("categories", "'uma frase'", "categories_form")]
    [InlineData("principal", "'uma frase'", "principal_form")]
    [InlineData("axis_values", "'sem-valor'", "axis_values_form")]
    [InlineData("support", "'uma frase'", "support_form")]
    public async Task DraftHoldsNoFreeText(string column, string value, string constraint)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        var refusal = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.First, item, $"undecided, principal_tied, {column}", $"false, false, {value}"));

        Assert.Equal($"{PostgresErrorCodes.CheckViolation}:annotation_draft_{constraint}", refusal);
    }

    private static AnnotationDrafts Lasting(AssignmentWorld world) => new(world.Content.DataSource, TimeSpan.FromDays(7));

    private static async Task<long> AssignedAsync(AssignmentWorld world)
    {
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        return item;
    }

    // The moment is the database's, so what was kept is compared without it.
    private static async Task<AnnotationDraft?> ReadAsync(AnnotationDrafts drafts, long person, long item) =>
        await drafts.OfAsync(1, person, item, Token) is { SavedAt: not null } kept ? kept with { SavedAt = null } : null;

    private static async Task<long> StoredAsync(AssignmentWorld world) => (long)(await world.Content.AsSuperuserInDomainAsync(1, Count))!;

    private static string Insert(long person, long item, string columns, string values) => string.Create(
        CultureInfo.InvariantCulture, $"INSERT INTO content.annotation_draft (domain_id, person_id, item_id, {columns}) VALUES (1, {person}, {item}, {values})");
}
