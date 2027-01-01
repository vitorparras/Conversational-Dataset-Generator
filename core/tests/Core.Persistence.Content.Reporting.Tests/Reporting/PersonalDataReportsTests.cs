using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Reporting;

/// <summary>
/// The queue of the reports of personal data (requirement 026): who annotates reports what they read and the item stays as it is, who curates the domain decides once, and each step has
/// its event, which says the report and the item and never the span.
/// </summary>
[Trait("Category", "Database")]
public sealed class PersonalDataReportsTests
{
    private const string OutsideTheRules = "CE007";
    private const string WrittenOnce = "CE006";
    private const string WithoutEvent = "CE005";

    private const string Rows =
        "SELECT coalesce(string_agg(concat_ws(':', id, item_id, span_start, span_end, span_unit, motive, reported_by, state, decided_by), ',' ORDER BY id), '') "
        + "FROM content.personal_data_report";

    private const string Events =
        "SELECT concat_ws('|', item_kind, item_id, step, reason, reference, actor_person_id) FROM public.custody_event WHERE item_kind = 'report' ORDER BY sequence";

    private const string ItemAsItIs =
        "SELECT string_agg(to_jsonb(t)::text, ',' ORDER BY t.id) || (SELECT string_agg(to_jsonb(c)::text, ',') FROM content.item_cleared c) FROM content.item_text t";

    private static readonly ReportPage Open = new(ReportState.Open, 10, 0);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReportIsRecordedWithItsEvent()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var before = await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs);

        var outcome = await RecordAsync(world, world.First, item, ReportMotive.Place, (0, 6), (7, 10));

        Assert.Equal(ReportOutcome.Recorded, outcome);
        Assert.Equal(
            $"1:{item}:0:6:code-point:place:{world.First}:open,2:{item}:7:10:code-point:place:{world.First}:open", await world.Content.AsSuperuserInDomainAsync(1, Rows));
        Assert.Equal(
            [$"report|1|report_recorded|administrative_act|item/{item}|{world.First}", $"report|2|report_recorded|administrative_act|item/{item}|{world.First}"],
            await world.Content.Database.FirstColumnAsOwnerAsync(Events));
        Assert.Equal(before, await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs));
    }

    [DatabaseFact]
    public async Task SameReportSentAgainWhileOpenIsTheFirst()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));

        var again = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));
        var byAnother = await RecordAsync(world, world.Second, item, ReportMotive.Name, (0, 6));

        Assert.Equal((ReportOutcome.Recorded, ReportOutcome.Recorded), (again, byAnother));
        Assert.Equal(new ReportCounts(2, 0, 0), await Reports(world).CountAsync(ContentActor.Person(world.Curator), 1, Token));
        Assert.Equal(2, (await world.Content.Database.FirstColumnAsOwnerAsync(Events)).Count);
    }

    [DatabaseTheory]
    [InlineData(ReportMotive.Name)]
    [InlineData(ReportMotive.Place)]
    [InlineData(ReportMotive.Context)]
    [InlineData(ReportMotive.Contact)]
    [InlineData(ReportMotive.Credential)]
    [InlineData(ReportMotive.Other)]
    public async Task EveryMotiveOfTheListIsKeptAndReadBack(ReportMotive motive)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        _ = await RecordAsync(world, world.First, item, motive, (0, 6));

        var read = Assert.Single(await Reports(world).PageAsync(ContentActor.Person(world.Curator), 1, Open, Token));
        Assert.Equal((1, item, 0, 6, motive, ReportState.Open, null, null, true), (read.Id, read.ItemId, read.Start, read.End, read.Motive, read.State, read.DecidedBy, read.DecidedAt, read.SameText));
    }

    [DatabaseFact]
    public async Task NothingIsRecordedWhenOneOfTheSpansIsNotOfTheTextShown()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var (_, outside) = await world.ConversationAsync();
        var clearance = await ClearanceAsync(world, item);
        AnnotationSupport shown = new(item, 1, 0, 6, clearance);

        var changed = await Reports(world).RecordAsync(new(world.First, 1, [shown, shown with { Start = 7, End = 10, Clearance = clearance + 1 }], ReportMotive.Name), Token);
        var notTheirs = await Reports(world).RecordAsync(new(world.First, 1, [shown, new(outside, 1, 0, 6, await ClearanceAsync(world, outside))], ReportMotive.Name), Token);

        Assert.Equal((ReportOutcome.TextChanged, ReportOutcome.ItemNotFound), (changed, notTheirs));
        Assert.Equal(string.Empty, await world.Content.AsSuperuserInDomainAsync(1, Rows));
        Assert.Empty(await world.Content.Database.FirstColumnAsOwnerAsync(Events));
    }

    [DatabaseFact]
    public async Task ItemOfAnotherInTheConversationIsReportedInTheNameOfWhoReadsIt()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", 2);
        _ = (await world.AssignAsync(items[0], world.First), await world.AssignAsync(items[1], world.Second));
        var before = await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs);

        var first = await RecordAsync(world, world.First, items[1], ReportMotive.Name, (0, 6));
        var again = await RecordAsync(world, world.First, items[1], ReportMotive.Name, (0, 6));

        Assert.Equal((ReportOutcome.Recorded, ReportOutcome.Recorded), (first, again));
        Assert.Equal($"1:{items[1]}:0:6:code-point:name:{world.First}:open", await world.Content.AsSuperuserInDomainAsync(1, Rows));
        Assert.Equal([$"report|1|report_recorded|administrative_act|item/{items[1]}|{world.First}"], await world.Content.Database.FirstColumnAsOwnerAsync(Events));
        Assert.Equal(before, await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs));
    }

    [DatabaseFact]
    public async Task RejectionLeavesTheItemUnchanged()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));
        var before = await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs);

        var outcome = await Reports(world).RejectAsync(world.Curator, 1, 1, Token);

        Assert.Equal(ReportDecisionOutcome.Decided, outcome);
        Assert.Equal(before, await world.Content.AsSuperuserInDomainAsync(1, ItemAsItIs));
        var read = await Reports(world).FindAsync(ContentActor.Person(world.Curator), 1, 1, Token);
        Assert.Equal((ReportState.Rejected, "zqx-curator"), (read?.State, read?.DecidedBy));
        Assert.NotNull(read?.DecidedAt);
        Assert.Equal($"report|1|report_rejected|administrative_act|item/{item}|{world.Curator}", (await world.Content.Database.FirstColumnAsOwnerAsync(Events))[^1]);
    }

    [DatabaseFact]
    public async Task SecondDecisionOfAReportIsRefused()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));
        _ = await Reports(world).RejectAsync(world.Curator, 1, 1, Token);

        var second = await Reports(world).RejectAsync(world.Curator, 1, 1, Token);
        var past = await world.RefusalAsync(ContentActor.Person(world.Curator), $"UPDATE content.personal_data_report SET state = 'confirmed', decided_by = {world.Curator}");

        Assert.Equal((ReportDecisionOutcome.AlreadyDecided, $"{WrittenOnce}:"), (second, past));
        Assert.Equal(2, (await world.Content.Database.FirstColumnAsOwnerAsync(Events)).Count);
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesTheDomainDecides()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));

        var outcomes = new List<ReportDecisionOutcome>();
        foreach (var person in new[] { world.First, world.Second, world.Arbiter })
        {
            outcomes.Add(await Reports(world).RejectAsync(person, 1, 1, Token));
        }

        outcomes.Add(await Reports(world).RejectAsync(world.Curator, 1, 2, Token));
        var past = await world.RefusalAsync(ContentActor.Person(world.First), $"UPDATE content.personal_data_report SET state = 'rejected', decided_by = {world.First}");

        Assert.All(outcomes, outcome => Assert.Equal(ReportDecisionOutcome.NotFound, outcome));
        Assert.Equal($"{OutsideTheRules}:personal_data_report_decided_by_the_curation", past);
        Assert.Equal(new ReportCounts(1, 0, 0), await Reports(world).CountAsync(ContentActor.Person(world.Curator), 1, Token));
    }

    [DatabaseFact]
    public async Task ReportIsReachedByWhoMadeItAndByTheCurationAlone()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));

        var seen = new List<object?>();
        foreach (var person in new[] { world.First, world.Curator, world.Second, world.Arbiter })
        {
            seen.Add(await world.AsAsync(ContentActor.Person(person), "SELECT count(*) FROM content.personal_data_report"));
        }

        Assert.Equal([1L, 1L, 0L, 0L], seen);
    }

    [DatabaseFact]
    public async Task DatabaseRefusesAReportOfAnotherPersonOrWithoutItsEvent()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var clearance = await ClearanceAsync(world, item);

        var ofAnother = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.Second, item, clearance, "name"));
        var byTheCuration = await world.RefusalAsync(ContentActor.Person(world.Curator), Insert(world.Curator, item, clearance, "name"));
        var withoutEvent = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.First, item, clearance, "name"));
        var unlisted = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.First, item, clearance, "zqx-livre"));

        Assert.Equal($"{OutsideTheRules}:personal_data_report_by_who_annotates", ofAnother);
        Assert.Equal($"{OutsideTheRules}:personal_data_report_by_who_annotates", byTheCuration);
        Assert.Equal($"{WithoutEvent}:", withoutEvent);
        Assert.Equal($"{PostgresErrorCodes.CheckViolation}:personal_data_report_motive_listed", unlisted);
    }

    [DatabaseFact]
    public async Task DecisionWithoutItsEventIsRefusedByTheDatabase()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));

        var refused = await world.RefusalAsync(ContentActor.Person(world.Curator), $"UPDATE content.personal_data_report SET state = 'rejected', decided_by = {world.Curator}");

        Assert.Equal($"{WithoutEvent}:", refused);
    }

    [DatabaseFact]
    public async Task ReportSaysWhenTheTextIsNoLongerTheOneReported()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 6));

        // What a rerun does to the clearance, which it writes again with the new text.
        _ = await world.Content.AsSuperuserInDomainAsync(1, $"DELETE FROM content.item_cleared WHERE item_id = {item}");

        var read = await Reports(world).FindAsync(ContentActor.Person(world.Curator), 1, 1, Token);
        Assert.False(read?.SameText);
    }

    [DatabaseFact]
    public async Task PageBringsTheStateAskedTheOldestFirst()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, world.First, item, ReportMotive.Name, (0, 2), (2, 4), (4, 6));
        _ = await Reports(world).RejectAsync(world.Curator, 1, 2, Token);
        var curator = ContentActor.Person(world.Curator);

        var open = await Reports(world).PageAsync(curator, 1, Open, Token);
        var second = await Reports(world).PageAsync(curator, 1, new(ReportState.Open, 1, 1), Token);
        var rejected = await Reports(world).PageAsync(curator, 1, new(ReportState.Rejected, 10, 0), Token);
        var confirmed = await Reports(world).PageAsync(curator, 1, new(ReportState.Confirmed, 10, 0), Token);

        Assert.Equal([1L, 3L], open.Select(report => report.Id));
        Assert.Equal([3L], second.Select(report => report.Id));
        Assert.Equal([2L], rejected.Select(report => report.Id));
        Assert.Empty(confirmed);
        Assert.Equal(new ReportCounts(2, 0, 1), await Reports(world).CountAsync(curator, 1, Token));
    }

    private static PersonalDataReports Reports(AssignmentWorld world) => new(world.Content.DataSource, TimeProvider.System);

    private static async Task<long> AssignedAsync(AssignmentWorld world)
    {
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        return item;
    }

    private static async Task<long> ClearanceAsync(AssignmentWorld world, long item) =>
        Assert.NotNull(await new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(world.First, 1, item, Token));

    private static async Task<ReportOutcome> RecordAsync(AssignmentWorld world, long person, long item, ReportMotive motive, params (int Start, int End)[] spans)
    {
        var clearance = await ClearanceAsync(world, item);
        var marked = spans.Select((span, at) => new AnnotationSupport(item, at + 1, span.Start, span.End, clearance)).ToList();
        return await Reports(world).RecordAsync(new(person, 1, marked, motive), Token);
    }

    private static string Insert(long person, long item, long clearance, string motive) => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) VALUES (1, {item}, 0, 6, 'code-point', {clearance}, '{motive}', {person})");
}
