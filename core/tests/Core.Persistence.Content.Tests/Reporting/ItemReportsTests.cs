using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>
/// The decision on the open reports of an item (requirement 026): the span confirmed gives its place to a marker in the pseudonymized text, the neighbours and the original stay as they
/// were, and every report is closed with its event in the same transaction.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemReportsTests
{
    private const string Marker = "PESSOA_90000001";
    private const string Other = "LUGAR_90000002";

    private const string ItemBesidesTheText = "SELECT (to_jsonb(i) - 'pseudonymized_text')::text || (SELECT string_agg(to_jsonb(m)::text, ',') FROM content.reversal_map m) FROM content.item_text i";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ConfirmationReplacesTheSpanKeepsTheOriginalSealedAndAddsTheEvent()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var before = await world.People.Content.AsSuperuserInDomainAsync(1, ItemBesidesTheText);

        var outcome = await world.DecideAsync(Confirmed(Marker, 1));

        var events = await world.EventsAsync();
        Assert.Equal((ItemDecisionOutcome.Decided, "confirmed", $"zqx 😀 um. {Marker} zqx tres."), (outcome, await world.StatesAsync(), await world.TextAsync()));
        Assert.Equal(before, await world.People.Content.AsSuperuserInDomainAsync(1, ItemBesidesTheText));
        Assert.Equal(
            [
                $"report|1|report_confirmed|administrative_act|item/{world.Item}|{world.People.Curator}",
                $"item_text|{world.Item}|pseudonymized_text_read|content_read|system",
                $"item_text|{world.Item}|item_cleared|content_read|system",
            ],
            events);
    }

    [DatabaseFact]
    public async Task ConfirmationMarksSpanAnnotationsStale()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var app = world.People.Content.DataSource;
        var clearance = await world.ClearanceAsync(world.People.First);
        var ofSpan = SeededAnnotations.Row(1, world.People.First, world.Item) with { Span = new AnnotationSpan(0, 9, clearance) };
        var supported = SeededAnnotations.Row(1, world.People.First, world.Item) with { Support = AnnotationSupport.LinesOf([new(world.Item, 1, 10, 19, clearance)]) };
        _ = await SeededAnnotations.TryRecordAsync(app, ofSpan);
        _ = await SeededAnnotations.TryRecordAsync(app, supported);
        _ = await SeededAnnotations.RecordAsync(app, 1, world.People.Second, world.Item);
        var curator = ContentActor.Person(world.People.Curator);
        var said = await world.Items.ReadAsync(curator, 1, world.Item, Token);

        _ = await world.DecideAsync(Confirmed(Marker, 1));

        var marked = await world.People.Content.AsSuperuserInDomainAsync(
            1, "SELECT (SELECT count(*) FROM content.annotation_stale) || ',' || (SELECT count(*) FROM content.annotation_support WHERE stale_at IS NOT NULL)");
        Assert.Equal((2L, "1,1", 0L), (said.Annotations, marked, (await world.Items.ReadAsync(curator, 1, world.Item, Token)).Annotations));
    }

    [DatabaseFact]
    public async Task AnnotationsAreCountedForTheCurationAlone()
    {
        await using var world = await ReportedWorld.CreateAsync();
        var clearance = await world.ClearanceAsync(world.People.First);
        _ = await SeededAnnotations.TryRecordAsync(
            world.People.Content.DataSource, SeededAnnotations.Row(1, world.People.First, world.Item) with { Span = new AnnotationSpan(0, 9, clearance) });

        var curator = await world.Items.ReadAsync(ContentActor.Person(world.People.Curator), 1, world.Item, Token);
        var another = await world.Items.ReadAsync(ContentActor.Person(world.People.Second), 1, world.Item, Token);

        Assert.Equal((1L, 0L), (curator.Annotations, another.Annotations));
    }

    [DatabaseFact]
    public async Task ConfirmationTakesTheWordAndTheKeyOfTheDoubtsOfTheItem()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        Assert.Equal(GlossaryDoubtOutcome.Raised, await world.DoubtAsync("dois"));
        Assert.Equal(GlossaryDoubtOutcome.Raised, await world.DoubtAsync("tres"));

        var outcome = await world.DecideAsync(Confirmed(Marker, 1));

        Assert.Equal((ItemDecisionOutcome.Decided, "t|t|t,t|t|t"), (outcome, await world.DoubtsAsync()));
    }

    [DatabaseFact]
    public async Task RejectionLeavesTheDoubtsOfTheItem()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        Assert.Equal(GlossaryDoubtOutcome.Raised, await world.DoubtAsync("dois"));
        Assert.Equal(GlossaryDoubtOutcome.Raised, await world.DoubtAsync("tres"));

        var outcome = await world.DecideAsync(Rejected(1));

        Assert.Equal((ItemDecisionOutcome.Decided, "f|f|f,f|f|f"), (outcome, await world.DoubtsAsync()));
    }

    [DatabaseFact]
    public async Task DoubtRaisedBesideTheConfirmationKeepsNoWord()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var decided = ItemDecisionOutcome.NotRecorded;
        var raised = GlossaryDoubtOutcome.Raised;

        await world.TogetherAsync(
            "SELECT 1", async () => decided = await world.DecideAsync(Confirmed(Marker, 1)), async () => raised = await world.DoubtAsync("dois"));

        Assert.Equal((ItemDecisionOutcome.Decided, GlossaryDoubtOutcome.TextChanged, null), (decided, raised, await world.DoubtsAsync()));
    }

    // The doubt is written and holds the item, and waits at its commit: the confirmation that came meanwhile waits for it.
    [DatabaseFact]
    public async Task DoubtWrittenBeforeTheConfirmationBesideItLosesItsWordAndItsKey()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        await world.People.Content.Database.RunAsOwnerAsync(
            "CREATE FUNCTION public.zqx_wait() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_catalog.pg_advisory_xact_lock(1); RETURN NULL; END $$",
            "CREATE CONSTRAINT TRIGGER zqx_wait AFTER INSERT ON content.glossary_doubt DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.zqx_wait()");
        var raised = GlossaryDoubtOutcome.NotRaised;
        var decided = ItemDecisionOutcome.NotRecorded;

        await world.HeldAsync(
            "SELECT pg_advisory_xact_lock(1)", "SELECT 1", async () => raised = await world.DoubtAsync("dois"), async () => decided = await world.DecideAsync(Confirmed(Marker, 1)));

        Assert.Equal((GlossaryDoubtOutcome.Raised, ItemDecisionOutcome.Decided, "t|t|t"), (raised, decided, await world.DoubtsAsync()));
    }

    [DatabaseFact]
    public async Task TwoSpansOfTheItemAreReplacedTogether()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One, Three);

        var outcome = await world.DecideAsync(Confirmed(Marker, 1), Confirmed(Other, 2));

        Assert.Equal((ItemDecisionOutcome.Decided, "confirmed,confirmed", $"{Marker} zqx dois. {Other}"), (outcome, await world.StatesAsync(), await world.TextAsync()));
    }

    [DatabaseFact]
    public async Task OneSpanIsReplacedWhileTheOtherIsRejected()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One, Two);

        var outcome = await world.DecideAsync(Rejected(1), Confirmed(Other, 2));

        var decided = (await world.EventsAsync()).Where(line => line.StartsWith("report|", StringComparison.Ordinal));
        Assert.Equal((ItemDecisionOutcome.Decided, "rejected,confirmed", $"zqx 😀 um. {Other} zqx tres."), (outcome, await world.StatesAsync(), await world.TextAsync()));
        Assert.Equal(
            [
                $"report|1|report_rejected|administrative_act|item/{world.Item}|{world.People.Curator}",
                $"report|2|report_confirmed|administrative_act|item/{world.Item}|{world.People.Curator}",
            ],
            decided);
    }

    [DatabaseFact]
    public async Task SameSpanReportedByTwoPeopleIsReplacedOnceAndClosesBoth()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        _ = await world.ReportAsync(world.People.Second, ReportMotive.Place, Two);

        var outcome = await world.DecideAsync(Confirmed(Marker, 1, 2));

        var decided = (await world.EventsAsync()).Count(line => line.Contains("report_confirmed", StringComparison.Ordinal));
        Assert.Equal((ItemDecisionOutcome.Decided, "confirmed,confirmed", $"zqx 😀 um. {Marker} zqx tres.", 2), (outcome, await world.StatesAsync(), await world.TextAsync(), decided));
        var counted = await world.Reports.CountConfirmedAsync(ContentActor.Person(world.People.Curator), 1, Token);
        Assert.Equal([KeyValuePair.Create(ReportMotive.Name, 1L), KeyValuePair.Create(ReportMotive.Place, 1L)], counted.OrderBy(motive => motive.Key));
    }

    [DatabaseFact]
    public async Task SpanInsideAnotherConfirmedGoesWithIt()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two, Whole);

        var outcome = await world.DecideAsync(Confirmed(Other, 1), Confirmed(Marker, 2));

        Assert.Equal((ItemDecisionOutcome.Decided, "confirmed,confirmed", Marker), (outcome, await world.StatesAsync(), await world.TextAsync()));
    }

    [DatabaseFact]
    public async Task RejectionOfEveryReportLeavesTheTextUnopened()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One, Two);
        const string Item = "SELECT to_jsonb(i)::text || (SELECT to_jsonb(c)::text FROM content.item_cleared c) FROM content.item_text i";
        var before = await world.People.Content.AsSuperuserInDomainAsync(1, Item);

        var outcome = await world.DecideAsync(Rejected(1), Rejected(2));

        Assert.Equal((ItemDecisionOutcome.Decided, "rejected,rejected", 2), (outcome, await world.StatesAsync(), (await world.EventsAsync()).Count));
        Assert.Equal(before, await world.People.Content.AsSuperuserInDomainAsync(1, Item));
    }

    [DatabaseFact]
    public async Task MarkerAnotherBatchHoldsIsDrawnAgain()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        _ = await world.People.Content.AsSuperuserInDomainAsync(2, $"INSERT INTO content.marker_in_use (domain_id, batch_id, marker, kind) VALUES (2, 2, '{Marker}', 'person')");
        var draws = new Queue<string>([Marker, Other]);

        var outcome = await world.DecideAsync(new SpanDecision([1], draws.Dequeue));

        Assert.Equal((ItemDecisionOutcome.Decided, $"zqx 😀 um. {Other} zqx tres."), (outcome, await world.TextAsync()));
    }
}
