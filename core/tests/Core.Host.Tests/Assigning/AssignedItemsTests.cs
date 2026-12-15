using System.Globalization;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Assigning;

/// <summary>
/// The assignment by the rule of the domain, from the batch accepted to the item opened: whoever annotates in the domain gets every item of it, the list of one person tells nothing of
/// another, and the address of an item not assigned answers as one that does not exist.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignedItemsTests
{
    private const string Events =
        "SELECT concat_ws('|', item_kind, item_id, reference, coalesce(actor_person_id::text, 'system')) FROM public.custody_event WHERE step = 'assignment_made' ORDER BY sequence";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AcceptedBatchIsAssignedToEveryAnnotatorOfTheDomain()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(
            [
                "INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem'), ('zqx-de-fora', 'Anotação')",
                .. SeededGrants.FollowingTheRegistry,
            ]);
        await SeededGrants.RevokeAsync(world.Database, await PersonAsync(world, "zqx-de-fora"), SubmissionWorld.NameOf(SubmissionWorld.Domain));
        var second = await PersonAsync(world, "zqx-anotadora-b");
        var batch = Assert.NotNull((await world.SubmitAsync(SubmissionWorld.Request())).Batch);
        var before = await ListsAsync(world);

        await world.AcceptReviewedAsync(batch);

        var items = string.Join(',', await world.StoredAsync("SELECT item_id::text FROM content.item_listing ORDER BY item_id"));
        Assert.NotEqual(string.Empty, items);
        Assert.Equal([string.Empty, string.Empty, string.Empty, string.Empty], before);
        Assert.Equal([items, items, string.Empty, string.Empty], await ListsAsync(world));
        Assert.Equal(
            [$"ingestion_batch|{batch}|pessoa/{SubmissionWorld.Person}|system", $"ingestion_batch|{batch}|pessoa/{second}|system"], await world.Database.FirstColumnAsOwnerAsync(Events));
    }

    [DatabaseFact]
    public async Task MyListShowsNoHintOfAnotherPerson()
    {
        await using var shared = await ReversalScreensWorld.StartAsync();
        await using var alone = await ReversalScreensWorld.StartAsync();
        await shared.Submissions.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var other = await PersonAsync(shared.Submissions, "zqx-anotadora-b");
        await SeededGrants.GrantAsync(shared.Submissions.Database, other, SubmissionWorld.NameOf(SubmissionWorld.Domain), "Anotação");

        var (inBoth, mine) = (await MaterialAsync(shared), await MaterialAsync(alone));
        await SeededAnnotations.VersionAsync(shared.Submissions.DataSource, SubmissionWorld.Domain);
        await SeededAnnotations.VersionAsync(alone.Submissions.DataSource, SubmissionWorld.Domain);
        _ = await SeededAnnotations.RecordAsync(shared.Submissions.DataSource, SubmissionWorld.Domain, other, inBoth);

        var lists = new[] { await ListAsync(shared.Submissions, ReversalScreensWorld.Annotator), await ListAsync(alone.Submissions, ReversalScreensWorld.Annotator) };
        var pages = new[]
        {
            await shared.GetAsync(ScreenPaths.MarkingItemOf(inBoth), ReversalScreensWorld.Annotator), await alone.GetAsync(ScreenPaths.MarkingItemOf(mine), ReversalScreensWorld.Annotator),
        };
        Assert.Equal(string.Empty, await ListAsync(shared.Submissions, other));
        Assert.Equal(mine.ToString(CultureInfo.InvariantCulture), lists[1]);
        Assert.Equal(lists[1], lists[0]);
        Assert.Equal((HttpStatusCode.OK, pages[1].Page), (pages[0].Status, pages[0].Page));
    }

    [DatabaseFact]
    public async Task N2ServesOnlyWhatIsAssignedToMe()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var item = await MaterialAsync(world);
        var readings = new Dictionary<string, string> { ["leituras"] = "0" };
        var assigned = await world.GetAsync(ScreenPaths.MarkingItemOf(item), ReversalScreensWorld.Annotator);
        var removed = await new Assignments(world.Submissions.DataSource, TimeProvider.System)
            .RemoveAsync(new AssignmentRequest(SubmissionWorld.Domain, item, ReversalScreensWorld.Annotator, world.Curator), Token);

        var page = await world.GetAsync(ScreenPaths.MarkingItemOf(item), ReversalScreensWorld.Annotator);
        var opened = await world.PostAsync(ScreenPaths.MarkingItemOf(item), readings, ReversalScreensWorld.Annotator);
        var missing = await world.GetAsync(ScreenPaths.MarkingItemOf(999_999), ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, AssignmentOutcome.Removed), (assigned.Status, removed.Outcome));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (page.Status, opened.Status));
        Assert.Equal(Without(missing.Page, 999_999), Without(page.Page, item));
        Assert.DoesNotContain("zqx secao unica", opened.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'"));
    }

    [DatabaseFact]
    public async Task GrantPastItsEndLosesItsItemsInTheDailyRound()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await MaterialAsync(world);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' "
            + $"WHERE person_id = {ReversalScreensWorld.Annotator}; ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");
        const string InForce = "SELECT count(*)::text FROM content.assignment WHERE removed_at IS NULL";
        var before = await world.ScalarAsync(InForce);

        using var service = new GrantEndingService(world.Submissions.DataSource, 7, TimeProvider.System, NullLogger<GrantEndingService>.Instance);
        await service.StartAsync(Token);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(TimeSpan.FromSeconds(20));
        while (await world.ScalarAsync(InForce) != "0")
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), patience.Token);
        }

        await service.StopAsync(Token);
        Assert.Equal(("1", "1"), (before, await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'assignment_removed' AND item_kind = 'domain_grant'")));
    }

    private static string Without(string page, long item) => page.Replace(ScreenPaths.MarkingItemOf(item), "/zqx", StringComparison.Ordinal);

    private static async Task<long> MaterialAsync(ReversalScreensWorld world) =>
        Assert.Single(await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0))));

    private static async Task<long> PersonAsync(SubmissionWorld world, string name) => long.Parse(
        Assert.Single(await world.Database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.person WHERE name = '{name}'")), CultureInfo.InvariantCulture);

    // The lists of the two who annotate in the domain, of who arbitrates there and of who annotates only in the other.
    private static async Task<string[]> ListsAsync(SubmissionWorld world) =>
    [
        await ListAsync(world, SubmissionWorld.Person), await ListAsync(world, await PersonAsync(world, "zqx-anotadora-b")), await ListAsync(world, await PersonAsync(world, "zqx-arbitra")),
        await ListAsync(world, await PersonAsync(world, "zqx-de-fora")),
    ];

    private static async Task<string> ListAsync(SubmissionWorld world, long person) => string.Join(
        ',',
        (await new WorkList(world.DataSource, TimeSpan.FromDays(7)).PageAsync(SubmissionWorld.Domain, person, new WorkRequest(null, 1, 100), Token)).Items
            .Select(item => item.ItemId.ToString(CultureInfo.InvariantCulture)));
}
