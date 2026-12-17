using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>What a person still has to annotate: only theirs, the longest assigned first, cut in pages by the server, with the items that hold a draft marked and still counted as to annotate.</summary>
[Trait("Category", "Database")]
public sealed class WorkListTests
{
    private static readonly AnnotationDraft Marked = new() { Categories = "zqx-cat-a", Principal = "zqx-cat-a" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ListIsReadByPagesAndLeavesTheEmptiedOut()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var items = new[] { await world.ItemAsync(), await world.ItemAsync(), await world.ItemAsync() };
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        var first = await world.Work.PageAsync(1, world.First, new WorkRequest(null, 1, 2), Token);
        var last = await world.Work.PageAsync(1, world.First, new WorkRequest(null, 9, 2), Token);
        var emptied = await world.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(world.Curator), 1, items[1], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);

        Assert.Equal((new WorkTotals(3, 0), 1, 2), (first.Totals, first.Page, first.PageCount));
        Assert.Equal((new WorkTotals(3, 0), 2, 2), (last.Totals, last.Page, last.PageCount));
        Assert.Equal(items, first.Items.Concat(last.Items).Select(item => item.ItemId));
        Assert.Equal((EmptyingOutcome.Emptied, AssignmentOutcome.ItemNotFound), (emptied.Outcome, (await world.AssignAsync(items[1], world.Second)).Outcome));
        Assert.InRange(first.Items[0].AssignedAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal($"{items[0]},{items[2]}", await world.MineAsync(world.First));
    }

    [DatabaseFact]
    public async Task LongestAssignedComesFirstWhateverTheOrderOfTheItems()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (older, newer) = (await world.ItemAsync(), await world.ItemAsync());

        _ = await world.AssignAsync(newer, world.First);
        _ = await world.AssignAsync(older, world.First);

        Assert.Equal($"{newer},{older}", await world.MineAsync(world.First));
    }

    [DatabaseFact]
    public async Task DraftMarksTheItemOfWhoKeptItAloneAndTheFilterTellsThemApart()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (drafted, untouched) = (await AssignedAsync(world), await AssignedAsync(world));
        _ = await Drafts(world).KeepAsync(1, world.First, drafted, Marked, Token);

        var all = await PageAsync(world, world.First, null);
        var withDraft = await PageAsync(world, world.First, true);
        var without = await PageAsync(world, world.First, false);
        var ofTheOther = await PageAsync(world, world.Second, null);

        Assert.Equal([(drafted, true), (untouched, false)], all.Items.Select(item => (item.ItemId, item.Drafted)));
        Assert.Equal([drafted], withDraft.Items.Select(item => item.ItemId));
        Assert.Equal([untouched], without.Items.Select(item => item.ItemId));
        Assert.All([all, withDraft, without], page => Assert.Equal(new WorkTotals(2, 1), page.Totals));
        Assert.Equal(new WorkTotals(2, 1), await world.Work.TotalsAsync(1, world.First, Token));
        Assert.Equal((new WorkTotals(2, 0), true), (ofTheOther.Totals, ofTheOther.Items.All(item => !item.Drafted)));
    }

    [DatabaseFact]
    public async Task PagesAreCountedOverWhatTheFilterKeeps()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var drafted = await AssignedAsync(world);
        _ = await AssignedAsync(world);
        _ = await AssignedAsync(world);
        _ = await Drafts(world).KeepAsync(1, world.First, drafted, Marked, Token);

        var pages = new List<int>();
        foreach (var filter in new bool?[] { null, true, false })
        {
            pages.Add((await world.Work.PageAsync(1, world.First, new WorkRequest(filter, 1, 1), Token)).PageCount);
        }

        Assert.Equal([3, 1, 2], pages);
    }

    [DatabaseFact]
    public async Task DraftPastItsTermMarksNothing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await Drafts(world).KeepAsync(1, world.First, item, Marked, Token);

        var expired = await new WorkList(world.Content.DataSource, TimeSpan.FromMicroseconds(1)).TotalsAsync(1, world.First, Token);

        Assert.Equal((new WorkTotals(1, 1), new WorkTotals(1, 0)), (await world.Work.TotalsAsync(1, world.First, Token), expired));
    }

    [DatabaseFact]
    public async Task DraftFromBeforeTheItemWasGivenAgainMarksNothing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await Drafts(world).KeepAsync(1, world.First, item, Marked, Token);

        _ = await world.RemoveAsync(item, world.First);
        var removed = await world.Work.TotalsAsync(1, world.First, Token);
        _ = await world.AssignAsync(item, world.First);

        Assert.Equal((new WorkTotals(0, 0), new WorkTotals(1, 0)), (removed, await world.Work.TotalsAsync(1, world.First, Token)));
    }

    // The draft of the whole is kept on the item it was marked from, which is where it is taken up again: the mark is there alone, and decides nothing.
    [DatabaseFact]
    public async Task DraftOfTheWholeMaterialMarksTheItemThatHoldsItAndDecidesNothing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 2);
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        _ = await Drafts(world).KeepAsync(1, world.First, items[0], Marked with { Whole = true }, Token);
        var kept = (await PageAsync(world, world.First, null), await world.Assignments.ProgressAsync(1, items[0], Token));
        var recorded = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch });
        var after = (await PageAsync(world, world.First, null), await world.Assignments.ProgressAsync(1, items[0], Token));

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal([(items[0], "conversation", true), (items[1], "conversation", false)], kept.Item1.Items.Select(item => (item.ItemId, item.Form, item.Drafted)));
        Assert.Equal([(items[0], false), (items[1], false)], after.Item1.Items.Select(item => (item.ItemId, item.Drafted)));
        Assert.Equal((new WorkTotals(2, 1), new WorkTotals(2, 0)), (kept.Item1.Totals, after.Item1.Totals));
        Assert.All([kept.Item2, after.Item2], progress => Assert.Equal(new ItemProgressCounts(0, 1), progress));
    }

    [DatabaseFact]
    public async Task ItemsOfOneDomainAreNotInTheListOfTheOther()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        _ = await AssignedAsync(world);

        var page = await world.Work.PageAsync(2, world.Second, new WorkRequest(null, 1, 50), Token);

        Assert.Equal((new WorkTotals(0, 0), 1, 1), (page.Totals, page.Page, page.PageCount));
        Assert.Empty(page.Items);
    }

    [DatabaseFact]
    public async Task WhoLostTheGrantOfTheDomainHasNothingThere()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        _ = await AssignedAsync(world);
        var before = await PageAsync(world, world.Second, null);

        await SeededGrants.RevokeAsync(world.Content.Database, world.Second, "zqx-domain-a");
        var after = await PageAsync(world, world.Second, null);

        Assert.Equal((new WorkTotals(1, 0), new WorkTotals(0, 0)), (before.Totals, after.Totals));
        Assert.Empty(after.Items);
    }

    private static AnnotationDrafts Drafts(AssignmentWorld world) => new(world.Content.DataSource, AssignmentWorld.DraftLifetime);

    private static Task<WorkPage> PageAsync(AssignmentWorld world, long person, bool? drafted) => world.Work.PageAsync(1, person, new WorkRequest(drafted, 1, 50), Token);

    private static async Task<long> AssignedAsync(AssignmentWorld world)
    {
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        return item;
    }
}
