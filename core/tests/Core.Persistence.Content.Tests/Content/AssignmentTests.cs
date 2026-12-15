using System.Globalization;
using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The assignment of the items: two people hold the same item and neither learns of the other, what a person decided leaves their list and nobody else's, how far an item is
/// comes from its decisions, only who annotates in the domain is assigned, and the end of the grant takes the assignments and never an annotation.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentTests
{
    private const string AnnotationsOfItem = "SELECT string_agg(author_id::text, ',' ORDER BY id) FROM content.annotation";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AssignmentsOfTwoPeopleCoexist()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();

        var outcomes = new[] { (await world.AssignAsync(item, world.First)).Outcome, (await world.AssignAsync(item, world.Second)).Outcome };
        var again = await world.AssignAsync(item, world.First);

        Assert.Equal([AssignmentOutcome.Assigned, AssignmentOutcome.Assigned], outcomes);
        Assert.Equal(AssignmentOutcome.AlreadyAssigned, again.Outcome);
        Assert.Equal(($"{item}", $"{item}"), (await world.MineAsync(world.First), await world.MineAsync(world.Second)));
        const string Seen = "SELECT string_agg(person_id::text, ',' ORDER BY id) FROM content.assignment";
        Assert.Equal(($"{world.First}", $"{world.Second}"), (await world.AsAsync(ContentActor.Person(world.First), Seen), await world.AsAsync(ContentActor.Person(world.Second), Seen)));
        Assert.Equal(
            [
                $"item_text|{item}|assignment_made|administrative_act|pessoa/{world.First}|{world.Curator}",
                $"item_text|{item}|assignment_made|administrative_act|pessoa/{world.Second}|{world.Curator}",
            ],
            await world.EventsAsync());
    }

    [DatabaseFact]
    public async Task OneOfTwoDecisionsIsNeitherNoneNorClosedAndSaysHowManyLack()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);

        var none = await ProgressAsync(world, item);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item, "zqx-cat-b");
        var one = await ProgressAsync(world, item);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.Second, item);
        var both = await ProgressAsync(world, item);

        Assert.Equal((ItemAnnotationState.NotStarted, 0, 2), (none.State, none.Made, none.Missing));
        Assert.Equal((ItemAnnotationState.Partial, 1, 1), (one.State, one.Made, one.Missing));
        Assert.Equal((ItemAnnotationState.Closed, 2, 0), (both.State, both.Made, both.Missing));
        Assert.Null(await world.Assignments.ProgressAsync(2, item, Token));
    }

    [DatabaseFact]
    public async Task AssignmentWithoutGrantIsRefusedAndRecorded()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();

        var refused = await world.AssignAsync(item, world.Arbiter);
        await world.Content.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-sem-concessao', 'Anotação')");
        var ungranted = await world.Content.PersonAsync("zqx-sem-concessao");
        var without = await world.AssignAsync(item, ungranted);
        var nowhere = await world.AssignAsync(item + 100, world.First);

        Assert.Equal(
            (AssignmentOutcome.WithoutGrant, AssignmentOutcome.WithoutGrant, AssignmentOutcome.ItemNotFound), (refused.Outcome, without.Outcome, nowhere.Outcome));
        Assert.Equal(
            [
                $"item_text|{item}|assignment_refused|assignee_without_grant|pessoa/{world.Arbiter}|{world.Curator}",
                $"item_text|{item}|assignment_refused|assignee_without_grant|pessoa/{ungranted}|{world.Curator}",
            ],
            await world.EventsAsync());
        Assert.Equal(0L, await world.AsAsync(ContentActor.Person(world.Curator), "SELECT count(*) FROM content.assignment"));
    }

    [DatabaseFact]
    public async Task DecidedByMeLeavesMyListAndStaysForTheOther()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (decided, waiting) = (await world.ItemAsync(), await world.ItemAsync());
        foreach (var item in new[] { decided, waiting })
        {
            _ = await world.AssignAsync(item, world.First);
            _ = await world.AssignAsync(item, world.Second);
        }

        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, decided);

        Assert.Equal(($"{waiting}", $"{decided},{waiting}"), (await world.MineAsync(world.First), await world.MineAsync(world.Second)));
        Assert.True(await world.Assignments.IsMineAsync(1, world.First, decided, Token));
    }

    // The superuser makes the annotation of the item one of an excerpt, so that the same annotation is seen deciding the item and then not.
    [DatabaseFact]
    public async Task AnnotationOfAnExcerptDecidesNoItem()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item);
        var decided = await world.MineAsync(world.First);

        _ = await world.Content.AsSuperuserAsync(
            "ALTER TABLE content.annotation DISABLE TRIGGER USER; UPDATE content.annotation SET target_kind = 'span', span_start = 0, span_end = 1, span_unit = 'code-point'; "
            + "ALTER TABLE content.annotation ENABLE TRIGGER USER");

        var progress = await ProgressAsync(world, item);
        Assert.Equal((string.Empty, $"{item}"), (decided, await world.MineAsync(world.First)));
        Assert.Equal((ItemAnnotationState.NotStarted, 0, 1), (progress.State, progress.Made, progress.Missing));
    }

    [DatabaseFact]
    public async Task UndecidableAlsoLeavesMyList()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);

        var undecided = new AnnotationRow(1, world.First, SeededAnnotations.Version, item) { UndecidedReason = "contexto-insuficiente", Scope = SeededAnnotations.ScopeOf(item) };
        var recorded = await new Annotations(world.Content.DataSource, TimeProvider.System).RecordAsync(undecided, Token);

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal((string.Empty, $"{item}"), (await world.MineAsync(world.First), await world.MineAsync(world.Second)));
    }

    [DatabaseFact]
    public async Task ListIsReadByPagesAndLeavesTheEmptiedOut()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var items = new[] { await world.ItemAsync(), await world.ItemAsync(), await world.ItemAsync() };
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        var first = await world.Assignments.MineAsync(1, world.First, after: 0, limit: 2, Token);
        var second = await world.Assignments.MineAsync(1, world.First, after: first[^1].ItemId, limit: 2, Token);
        var emptied = await world.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(world.Curator), 1, items[1], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);

        Assert.Equal(items, first.Concat(second).Select(item => item.ItemId));
        Assert.Equal((EmptyingOutcome.Emptied, AssignmentOutcome.ItemNotFound), (emptied.Outcome, (await world.AssignAsync(items[1], world.Second)).Outcome));
        Assert.InRange(first[0].AssignedAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal($"{items[0]},{items[2]}", await world.MineAsync(world.First));
    }

    [DatabaseFact]
    public async Task RemovalKeepsTheAnnotationOfAnother()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.Second, item);

        var removed = await world.RemoveAsync(item, world.First);
        var again = await world.RemoveAsync(item, world.First);

        var left = await ProgressAsync(world, item);
        Assert.Equal((AssignmentOutcome.Removed, AssignmentOutcome.NotAssigned), (removed.Outcome, again.Outcome));
        Assert.Equal((ItemAnnotationState.Closed, 1, 0), (left.State, left.Made, left.Missing));
        Assert.Equal($"{world.Second}", await world.AsAsync(ContentActor.Of(SystemWork.Assignment), AnnotationsOfItem));
        Assert.Equal((string.Empty, false), (await world.MineAsync(world.First), await world.Assignments.IsMineAsync(1, world.First, item, Token)));
        Assert.Equal($"item_text|{item}|assignment_removed|administrative_act|pessoa/{world.First}|{world.Curator}", (await world.EventsAsync())[^1]);
    }

    [DatabaseFact]
    public async Task RevocationRemovesTheAssignmentsOfThePerson()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (annotated, other) = (await world.ItemAsync(), await world.ItemAsync());
        foreach (var item in new[] { annotated, other })
        {
            _ = await world.AssignAsync(item, world.First);
            _ = await world.AssignAsync(item, world.Second);
        }

        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, annotated);

        var revoked = await new DomainGrantRegistry(world.Content.DataSource).RevokeAsync("zqx-active", "zqx-domain-a", Token);

        Assert.Equal(DomainGrantOutcome.Revoked, revoked);
        const string InForce = "SELECT string_agg(person_id || ':' || item_id, ',' ORDER BY id) FROM content.assignment WHERE removed_at IS NULL";
        Assert.Equal($"{world.Second}:{annotated},{world.Second}:{other}", await world.AsAsync(ContentActor.Person(world.Curator), InForce));
        Assert.Equal($"{world.First}", await world.AsAsync(ContentActor.Of(SystemWork.Assignment), AnnotationsOfItem));
        var last = (await world.EventsAsync())[^1].Split('|');
        Assert.Equal(("domain_grant", "assignment_removed", $"pessoa/{world.First}", "system"), (last[0], last[2], last[4], last[5]));
    }

    [DatabaseFact]
    public async Task GrantOfAnnotationReceivesEveryAcceptedItemOfTheDomain()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var items = new[] { await world.ItemAsync(), await world.ItemAsync() };
        await world.Content.Database.RunAsOwnerAsync(
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-nova', 'Anotação'), ('zqx-nova-b', 'Anotação'), ('zqx-nova-arbitra', 'Arbitragem')");
        var (byCommand, byCurator) = (await world.Content.PersonAsync("zqx-nova"), await world.Content.PersonAsync("zqx-nova-b"));
        await using var owner = NpgsqlDataSource.Create(world.Content.Database.OwnerConnectionString);
        var screen = new DomainGrantRegistry(world.Content.DataSource);

        var outcomes = new[]
        {
            await new DomainGrantRegistry(owner).GrantAsync("zqx-nova", "zqx-domain-a", Terms("Anotação"), Token),
            await screen.GrantAsync(world.Curator, "zqx-nova-b", "zqx-domain-a", Terms("Anotação"), Token),
            await screen.GrantAsync(world.Curator, "zqx-nova-arbitra", "zqx-domain-a", Terms("Arbitragem"), Token),
        };

        Assert.All(outcomes, outcome => Assert.Equal(DomainGrantOutcome.Granted, outcome));
        var all = string.Join(',', items);
        Assert.Equal((all, all), (await world.MineAsync(byCommand), await world.MineAsync(byCurator)));
        Assert.Equal(string.Empty, await world.MineAsync(await world.Content.PersonAsync("zqx-nova-arbitra")));
        var written = (await world.EventsAsync()).Select(line => line.Split('|')).Select(part => (part[0], part[2], part[4], part[5]));
        Assert.Equal([("domain_grant", "assignment_made", $"pessoa/{byCommand}", "system"), ("domain_grant", "assignment_made", $"pessoa/{byCurator}", "system")], written);

        static DomainGrantTerms Terms(string function) =>
            new(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), "zqx-finalidade: os testes", "zqx-termo/1", function);
    }

    [DatabaseFact]
    public async Task ExpiredGrantLosesItsAssignments()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        _ = await SeededAnnotations.RecordAsync(world.Content.DataSource, 1, world.First, item);

        _ = await world.Content.AsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' "
            + $"WHERE person_id = {world.Second.ToString(CultureInfo.InvariantCulture)} AND domain_id = 1; ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");

        var (left, mine, reached) = (await ProgressAsync(world, item), await world.MineAsync(world.Second), await world.Assignments.IsMineAsync(1, world.Second, item, Token));
        var rounds = new[] { await world.Assignments.RemoveExpiredAsync(Token), await world.Assignments.RemoveExpiredAsync(Token) };

        Assert.Equal((ItemAnnotationState.Closed, 1, 0), (left.State, left.Made, left.Missing));
        Assert.Equal((string.Empty, false), (mine, reached));
        Assert.Equal([null, null], rounds);
        var removal = Assert.Single(await world.EventsAsync(), line => line.Contains("assignment_removed", StringComparison.Ordinal)).Split('|');
        Assert.Equal(("domain_grant", $"pessoa/{world.Second}", "system"), (removal[0], removal[4], removal[5]));
        const string InForce = "SELECT string_agg(person_id::text, ',') FROM content.assignment WHERE removed_at IS NULL";
        Assert.Equal($"{world.First}", await world.AsAsync(ContentActor.Of(SystemWork.Assignment), InForce));
    }

    private static async Task<ItemAnnotationProgress> ProgressAsync(AssignmentWorld world, long item)
    {
        var counts = await world.Assignments.ProgressAsync(1, item, Token);
        Assert.NotNull(counts);
        return new ItemAnnotationProgress(counts.Made, counts.Missing);
    }
}
