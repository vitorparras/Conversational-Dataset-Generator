using System.Globalization;
using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The drafts of the annotation: one for each person, item and level, which nobody else reaches, gone when the annotation is recorded or when its term passes, and never counted as a decision.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationDraftsTests
{
    private const string Count = "SELECT count(*) FROM content.annotation_draft";

    // A sequence is not undone with the transaction, so only the first writing is refused.
    private const string ConflictOnce = """
        CREATE SEQUENCE public.zqx_writings;
        CREATE FUNCTION public.zqx_conflict() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ BEGIN
            IF nextval('public.zqx_writings') = 1 THEN RAISE EXCEPTION 'zqx' USING ERRCODE = 'serialization_failure'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER zqx_conflict BEFORE INSERT ON content.annotation_draft FOR EACH ROW EXECUTE FUNCTION public.zqx_conflict()
        """;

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
    public async Task EachLevelOfTheItemHasItsDraftAndTheLastOneKeptComesFirst()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, drafts) = (await AssignedAsync(world), Lasting(world));
        var ofWhole = Decided with { Whole = true, Principal = null };

        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);
        _ = await drafts.KeepAsync(1, world.First, item, ofWhole, Token);
        var wholeLast = await KeptAsync(drafts, world.First, item);
        _ = await drafts.KeepAsync(1, world.First, item, NotDecided, Token);

        Assert.Equal([ofWhole, Decided], wholeLast);
        Assert.Equal([NotDecided, ofWhole], await KeptAsync(drafts, world.First, item));
        Assert.Equal(2L, await StoredAsync(world));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordingOfOneLevelLeavesTheDraftOfTheOtherUntilItIsRecordedToo(bool wholeFirst)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 2);
        var (item, drafts, ofWhole) = (items[0], Lasting(world), Decided with { Whole = true });
        _ = await world.AssignAsync(item, world.First);
        _ = await drafts.KeepAsync(1, world.First, item, NotDecided, Token);
        _ = await drafts.KeepAsync(1, world.First, item, ofWhole, Token);

        await RecordAsync(wholeFirst);
        var left = await KeptAsync(drafts, world.First, item);
        var last = await drafts.LastRecordedAsync(1, world.First, item, whole: !wholeFirst, Token);
        var outcome = await drafts.KeepAsync(1, world.First, item, wholeFirst ? Decided : ofWhole, Token);
        await RecordAsync(!wholeFirst);

        Assert.Equal([wholeFirst ? NotDecided : ofWhole], left);
        Assert.Equal((null, DraftOutcome.Kept), (last, outcome));
        Assert.Equal(0L, await StoredAsync(world));

        async Task RecordAsync(bool whole) => Assert.Equal(AnnotationOutcome.Recorded, (await SeededAnnotations.TryRecordAsync(
            world.Content.DataSource, whole ? SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch } : SeededAnnotations.Row(1, world.First, item))).Outcome);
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
        var first = Assert.Single(await drafts.OfAsync(1, world.First, item, Token));

        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);

        Assert.True(Assert.Single(await drafts.OfAsync(1, world.First, item, Token)).SavedAt > first.SavedAt);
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
        Assert.Equal((null, Decided, Decided), (await ReadAsync(drafts, world.First, items[0]), await ReadAsync(drafts, world.First, items[1]), await ReadAsync(drafts, world.First, items[2])));
        Assert.Equal((ofWhole, ofWhole), (await ReadAsync(drafts, world.First, elsewhere), await ReadAsync(drafts, world.Second, items[0])));
    }

    [DatabaseFact]
    public async Task DraftSentBeforeTheRecordingIsNotKeptAfterIt()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 2);
        var (item, drafts, ofWhole) = (items[0], Lasting(world), Decided with { Whole = true });
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        var before = await drafts.LastRecordedAsync(1, world.First, item, true, Token);
        var recorded = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch });

        var late = await drafts.KeepAsync(1, world.First, item, ofWhole with { After = before }, Token);
        var ofTheOther = await drafts.KeepAsync(1, world.Second, item, ofWhole, Token);
        var since = await drafts.LastRecordedAsync(1, world.First, item, true, Token);

        Assert.Equal((null, recorded.Id), (before, since));
        Assert.Equal((DraftOutcome.Superseded, DraftOutcome.Kept, 1L), (late, ofTheOther, await StoredAsync(world)));
        Assert.Equal(DraftOutcome.Kept, await drafts.KeepAsync(1, world.First, item, ofWhole with { After = since }, Token));
    }

    [DatabaseFact]
    public async Task ItemRecordedKeepsNoDraftButOneOfTheWholeWhileAnotherOfItStands()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", 2);
        var (drafts, ofWhole) = (Lasting(world), Decided with { Whole = true });
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        _ = await drafts.KeepAsync(1, world.First, items[0], ofWhole, Token);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, items[0]);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, items[1]);

        var standing = (await drafts.KeepAsync(1, world.First, items[0], Decided, Token), await drafts.KeepAsync(1, world.First, items[0], ofWhole, Token));
        var without = (await drafts.KeepAsync(1, world.First, items[1], Decided, Token), await drafts.KeepAsync(1, world.First, items[1], ofWhole, Token));

        Assert.Equal((DraftOutcome.NotAssigned, DraftOutcome.Kept), standing);
        Assert.Equal((DraftOutcome.NotAssigned, DraftOutcome.NotAssigned), without);
        Assert.Equal(1L, await StoredAsync(world));
    }

    [DatabaseFact]
    public async Task RecordingOfTheWholeComesAfterADraftOfTheWholeAndNotAfterOneOfAnItem()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 2);
        _ = await world.AssignAsync(items[0], world.First);
        _ = await world.AssignAsync(items[1], world.First);
        _ = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch });

        var outcomes = (
            await Lasting(world).KeepAsync(1, world.First, items[1], Decided with { Whole = true }, Token), await Lasting(world).KeepAsync(1, world.First, items[1], Decided, Token));

        Assert.Equal((DraftOutcome.Superseded, DraftOutcome.Kept), outcomes);
    }

    [DatabaseFact]
    public async Task DraftKeptWhileTheItemIsBeingRecordedDoesNotOutliveTheRecording()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        var (kept, recorded) = await WhileHeldAsync(world, item, () => SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item)));

        Assert.Equal((DraftOutcome.Kept, AnnotationOutcome.Recorded, 0L), (kept, recorded.Outcome, await StoredAsync(world)));
    }

    [DatabaseFact]
    public async Task DraftKeptWhileTheItemIsBeingEmptiedDoesNotOutliveTheEmptying()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        var (kept, emptied) = await WhileHeldAsync(world, item, () => EmptyAsync(world, item));

        Assert.Equal((DraftOutcome.Kept, EmptyingOutcome.Emptied, 0L), (kept, emptied.Outcome, await StoredAsync(world)));
    }

    [DatabaseFact]
    public async Task EmptyingTheItemRemovesTheDraftsOfEveryoneOnItAndKeepsNoOther()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, other, drafts) = (await AssignedAsync(world), await AssignedAsync(world), Lasting(world));
        _ = await drafts.KeepAsync(1, world.First, item, Decided, Token);
        _ = await drafts.KeepAsync(1, world.First, item, Decided with { Whole = true }, Token);
        _ = await drafts.KeepAsync(1, world.Second, item, NotDecided, Token);
        _ = await drafts.KeepAsync(1, world.Second, other, NotDecided, Token);

        var emptied = await EmptyAsync(world, item);

        Assert.Equal((EmptyingOutcome.Emptied, 1L), (emptied.Outcome, await StoredAsync(world)));
        Assert.Equal(NotDecided, await ReadAsync(drafts, world.Second, other));
        Assert.Equal((DraftOutcome.Superseded, 1L), (await drafts.KeepAsync(1, world.First, item, Decided, Token), await StoredAsync(world)));
    }

    [DatabaseFact]
    public async Task ItemEmptiedWithoutTheApplicationLosesItsDraftsToo()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);

        _ = await world.Content.OwnerInDomainAsync(1, $"{ContentWorld.EmptiedEvent}; {ContentQueries.EmptyItemText}; {ContentQueries.EmptyReversalMaps}", ("id", item));

        Assert.Equal(0L, await StoredAsync(world));
    }

    [DatabaseFact]
    public async Task DraftThatMeetsAnotherWritingIsSentAgainAndKept()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await world.Content.AsSuperuserInDomainAsync(1, ConflictOnce);

        var outcome = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);

        Assert.Equal((DraftOutcome.Kept, 1L), (outcome, await StoredAsync(world)));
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

    private static Task<EmptyingResult> EmptyAsync(AssignmentWorld world, long item) =>
        world.Content.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(world.Curator), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);

    // The writing waits for the chain, which another writing holds, with what it reads already read; the draft is kept meanwhile, and the one who held the chain gives it up.
    private static async Task<(DraftOutcome Kept, T Written)> WhileHeldAsync<T>(AssignmentWorld world, long item, Func<Task<T>> write)
    {
        Task<T> writing;
        DraftOutcome kept;
        await using (var holding = await ContentTransaction.BeginAsync(world.Content.DataSource, ContentActor.Person(world.Curator), 1, Token))
        {
            await using var held = holding.CreateCommand(ContentWorld.EmptiedEvent);
            _ = held.Parameters.AddWithValue("id", item);
            _ = await held.ExecuteNonQueryAsync(Token);
            writing = write();
            await Contention.UntilSomeoneWaitsAsync(world.Content, writing: writing);
            kept = await Lasting(world).KeepAsync(1, world.First, item, Decided, Token);
        }

        return (kept, await writing.WaitAsync(TimeSpan.FromSeconds(30), Token));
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
    private static async Task<AnnotationDraft?> ReadAsync(AnnotationDrafts drafts, long person, long item) => (await KeptAsync(drafts, person, item)).SingleOrDefault();

    private static async Task<IReadOnlyList<AnnotationDraft>> KeptAsync(AnnotationDrafts drafts, long person, long item) =>
        [.. (await drafts.OfAsync(1, person, item, Token)).Where(kept => kept.SavedAt is not null).Select(kept => kept with { SavedAt = null })];

    private static async Task<long> StoredAsync(AssignmentWorld world) => (long)(await world.Content.AsSuperuserInDomainAsync(1, Count))!;

    private static string Insert(long person, long item, string columns, string values) => string.Create(
        CultureInfo.InvariantCulture, $"INSERT INTO content.annotation_draft (domain_id, person_id, item_id, {columns}) VALUES (1, {person}, {item}, {values})");
}
