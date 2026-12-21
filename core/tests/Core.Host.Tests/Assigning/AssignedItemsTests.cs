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
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Assigning;

/// <summary>
/// What the assignment opens to a person: the list of one tells nothing of another, the address of an item not assigned answers as one that does not exist, and a grant past its end takes
/// the items of the person along.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignedItemsTests
{
    private const string InForce = "SELECT count(*)::text FROM content.assignment WHERE removed_at IS NULL";

    private const string RemovedByTheGrant = "SELECT count(*)::text FROM public.custody_event WHERE step = 'assignment_removed' AND item_kind = 'domain_grant'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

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
        await SeededCampaigns.CoverAsync(alone.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);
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
        await PastTheEndAsync(world);
        var before = await world.ScalarAsync(InForce);

        var log = await RoundAsync(world);

        Assert.Equal(("1", "0", "1"), (before, await world.ScalarAsync(InForce), await world.ScalarAsync(RemovedByTheGrant)));
        Assert.DoesNotContain(log, line => line.StartsWith("Warning", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task RoundWhoseWarningFailsStillRemovesTheItemsOfTheGrantPastItsEnd()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await PastTheEndAsync(world);
        await world.Submissions.Database.ExecuteAsSuperuserAsync("ALTER TABLE public.person_notice RENAME TO zqx_notice");

        var log = await RoundAsync(world);

        Assert.Equal(("0", "1"), (await world.ScalarAsync(InForce), await world.ScalarAsync(RemovedByTheGrant)));
        Assert.Contains("O aviso de concessões perto do fim não rodou", Assert.Single(log, line => line.StartsWith("Warning", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    // An item of the annotator, whose grant in the domain ended a day ago.
    private static async Task PastTheEndAsync(ReversalScreensWorld world)
    {
        _ = await MaterialAsync(world);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' "
            + $"WHERE person_id = {ReversalScreensWorld.Annotator}; ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");
    }

    // One round of the service, over when it waits on the clock for the next one; what it wrote in the log.
    private static async Task<IReadOnlyList<string>> RoundAsync(ReversalScreensWorld world)
    {
        var clock = new TimerAnnouncingClock(DateTimeOffset.UtcNow);
        using var log = new RecordedLog();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(log));
        using var service = new GrantEndingService(world.Submissions.DataSource, 7, clock, factory.CreateLogger<GrantEndingService>());
        await service.StartAsync(Token);
        await clock.TimerCreated.WaitAsync(TimeSpan.FromSeconds(60), Token);
        await service.StopAsync(Token);
        return log.Lines;
    }

    private static string Without(string page, long item) => page.Replace(ScreenPaths.MarkingItemOf(item), "/zqx", StringComparison.Ordinal);

    private static async Task<long> MaterialAsync(ReversalScreensWorld world) =>
        Assert.Single(await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0))));

    private static async Task<long> PersonAsync(SubmissionWorld world, string name) => long.Parse(
        Assert.Single(await world.Database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.person WHERE name = '{name}'")), CultureInfo.InvariantCulture);

    private static async Task<string> ListAsync(SubmissionWorld world, long person) => string.Join(
        ',',
        (await new WorkList(world.DataSource, TimeSpan.FromDays(7)).PageAsync(SubmissionWorld.Domain, person, new WorkRequest(null, 1, 100), Token)).Items
            .Select(item => item.ItemId.ToString(CultureInfo.InvariantCulture)));
}
