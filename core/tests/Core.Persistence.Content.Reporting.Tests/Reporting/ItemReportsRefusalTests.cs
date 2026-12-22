using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>What refuses the decision on the open reports of an item, each time with nothing written: what changed since the person saw them, whom decides meanwhile, and the database.</summary>
[Trait("Category", "Database")]
public sealed class ItemReportsRefusalTests
{
    private const string Marker = "PESSOA_90000001";
    private const string Other = "PESSOA_90000002";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TextChangedSinceTheReportRefusesTheConfirmation()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One, Two);
        _ = await world.DecideAsync(Confirmed(Marker, 1), Rejected(2));
        _ = await world.ReportAsync(Three);

        // What a rerun does to the clearance, which it writes again with the new text.
        _ = await world.People.Content.AsSuperuserInDomainAsync(
            1, $"WITH gone AS (DELETE FROM content.item_cleared WHERE item_id = {world.Item} RETURNING domain_id) SELECT count(*) FROM gone");
        var before = await world.EverythingAsync();

        var outcome = await world.DecideAsync(Confirmed(Other, 3));

        Assert.Equal((ItemDecisionOutcome.Changed, before), (outcome, await world.EverythingAsync()));
    }

    [DatabaseFact]
    public async Task ReportThePersonDidNotSeeRefusesTheDecision()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One);
        _ = await world.ReportAsync(world.People.Second, ReportMotive.Name, One, Two);
        var before = await world.EverythingAsync();

        var ofTheSameSpan = await world.DecideAsync(Confirmed(Marker, 1), Confirmed(Other, 3));
        var ofAnotherSpan = await world.DecideAsync(Confirmed(Marker, 1, 2));
        var apart = await world.DecideAsync(Confirmed(Marker, 1), Rejected(2), Rejected(3));

        Assert.Equal([ItemDecisionOutcome.Changed, ItemDecisionOutcome.Changed, ItemDecisionOutcome.Changed], [ofTheSameSpan, ofAnotherSpan, apart]);
        Assert.Equal(before, await world.EverythingAsync());
    }

    [DatabaseFact]
    public async Task SecondConfirmationIsRefusedAfterTheFirstAndBesideIt()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var outcomes = new ItemDecisionOutcome[2];

        await world.TogetherAsync(
            "SELECT 1", async () => outcomes[0] = await world.DecideAsync(Confirmed(Marker, 1)), async () => outcomes[1] = await world.DecideAsync(Confirmed(Other, 1)));

        Assert.Equal([ItemDecisionOutcome.Decided, ItemDecisionOutcome.Changed], outcomes);
        Assert.Equal(ItemDecisionOutcome.Changed, await world.DecideAsync(Confirmed(Other, 1)));
        Assert.Equal(3, (await world.EventsAsync()).Count);
        Assert.Equal($"zqx 😀 um. {Marker} zqx tres.", await world.TextAsync());
    }

    [DatabaseFact]
    public async Task ReportMadeBesideTheConfirmationIsRefusedAsOfAnotherText()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var decided = ItemDecisionOutcome.NotRecorded;
        var reported = ReportOutcome.Recorded;

        await world.TogetherAsync(
            "SELECT 1", async () => decided = await world.DecideAsync(Confirmed(Marker, 1)), async () => reported = await world.ReportAsync(Three));

        Assert.Equal((ItemDecisionOutcome.Decided, ReportOutcome.TextChanged, "confirmed"), (decided, reported, await world.StatesAsync()));
        Assert.Empty((await world.Items.ReadAsync(ContentActor.Person(world.People.Curator), 1, world.Item, Token)).Reports);
    }

    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação' FROM public.person WHERE name = 'zqx-curator'")]
    public async Task WhoLeavesTheCurationWhileTheDecisionIsWrittenWritesNothing(string afterTheRevocation)
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var before = await world.EverythingAsync();
        var outcome = ItemDecisionOutcome.Decided;

        await world.TogetherAsync(
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.People.Curator} AND domain_id = 1; {afterTheRevocation}",
            async () => outcome = await world.DecideAsync(Confirmed(Marker, 1)));

        Assert.Equal((ItemDecisionOutcome.NotCuration, before), (outcome, await world.EverythingAsync()));
    }

    // The report is closed by then, and the decision waits for the chain: what refuses it is the text of the item, which no longer finds the report confirmed.
    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação' FROM public.person WHERE name = 'zqx-curator'")]
    public async Task WhoLeavesTheCurationAfterTheReportIsClosedWritesNothing(string afterTheRevocation)
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var before = await world.EverythingAsync();
        var outcome = ItemDecisionOutcome.Decided;

        await world.HeldAsync(
            "LOCK TABLE public.custody_event IN SHARE MODE",
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.People.Curator} AND domain_id = 1; {afterTheRevocation}",
            async () => outcome = await world.DecideAsync(Confirmed(Marker, 1)));

        Assert.Equal((ItemDecisionOutcome.NotCuration, before), (outcome, await world.EverythingAsync()));
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesTheDomainDecides()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var before = await world.EverythingAsync();

        // Who reported reaches the report, and the database refuses the decision; the others do not reach it.
        var outcomes = new List<ItemDecisionOutcome>();
        foreach (var person in new[] { world.People.First, world.People.Second, world.People.Arbiter })
        {
            outcomes.Add(await world.DecideAsync(person, Confirmed(Marker, 1)));
        }

        Assert.Equal([ItemDecisionOutcome.NotCuration, ItemDecisionOutcome.NotCuration, ItemDecisionOutcome.NotCuration], outcomes);
        Assert.Equal(before, await world.EverythingAsync());
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheCuration()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        await world.People.Content.Database.RunAsOwnerAsync("REVOKE UPDATE (pseudonymized_text) ON content.item_text FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.DecideAsync(Confirmed(Marker, 1)));

        Assert.Equal((PostgresErrorCodes.InsufficientPrivilege, "open"), (refused.SqlState, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task TextTheInstallationCannotOpenIsNotReplaced()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var before = await world.EverythingAsync();
        using var withoutTheLabel = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var outcome = await world.Items.DecideAsync(
            ReplacementOver(world.People.Content.DataSource, withoutTheLabel.Content), new ItemDecision(world.People.Curator, 1, world.Item, [Confirmed(Marker, 1)]), Token);

        Assert.Equal((ItemDecisionOutcome.TextUnavailable, before), (outcome, await world.EverythingAsync()));
    }

    [DatabaseFact]
    public async Task BrokenChainRecordsNeitherADecisionNorAReport()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        await world.People.Content.BreakTheChainAsync();
        var before = await world.EverythingAsync();

        var confirmed = await world.DecideAsync(Confirmed(Marker, 1));
        var rejected = await world.DecideAsync(Rejected(1));
        var reported = await world.ReportAsync(Three);

        Assert.Equal((ItemDecisionOutcome.NotRecorded, ItemDecisionOutcome.NotRecorded, ReportOutcome.NotRecorded), (confirmed, rejected, reported));
        Assert.Equal(before, await world.EverythingAsync());
    }

    // The report is closed, with its event, by the time the chain refuses the reading of the text to replace.
    [DatabaseFact]
    public async Task ConfirmationWhoseReadingTheChainRefusesIsNotRecorded()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        await ReversalReveals.RefuseInTheChainAsync(world.People.Content, "pseudonymized_text_read");
        var before = await world.EverythingAsync();

        var outcome = await world.DecideAsync(Confirmed(Marker, 1));

        Assert.Equal((ItemDecisionOutcome.NotRecorded, before), (outcome, await world.EverythingAsync()));
    }

    // The report is closed in the transaction by the time the chain refuses the event that closes it.
    [DatabaseFact]
    public Task ConfirmationThatTheChainRefusesIsNotRecorded() => ClosingRefusedAsync("report_confirmed", Confirmed(Marker, 1));

    // Only the rejection proves that the closing refused stops the decision: after a confirmation the replacement of the text fails too, and gives the same answer.
    [DatabaseFact]
    public Task RejectionThatTheChainRefusesIsNotRecorded() => ClosingRefusedAsync("report_rejected", Rejected(1));

    private static async Task ClosingRefusedAsync(string step, SpanDecision decision)
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        await ReversalReveals.RefuseInTheChainAsync(world.People.Content, step);
        var before = await world.EverythingAsync();

        var outcome = await world.DecideAsync(decision);

        Assert.Equal((ItemDecisionOutcome.NotRecorded, before), (outcome, await world.EverythingAsync()));
    }

    [DatabaseFact]
    public async Task DecisionOnNothingOfAnItemWithoutReportsIsRefused()
    {
        await using var world = await ReportedWorld.CreateAsync();

        Assert.Equal(ItemDecisionOutcome.Changed, await world.DecideAsync());
    }

    [DatabaseFact]
    public async Task ReplacementWithoutItsEventIsRefused()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var curator = ContentActor.Person(world.People.Curator);
        var confirm = $"UPDATE content.personal_data_report SET state = 'confirmed', decided_by = {world.People.Curator}";
        var recorded = confirm + "; INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) "
            + $"VALUES ({world.People.Curator}, 'report', 1, 'report_confirmed', 'administrative_act', 'item/{world.Item}')";

        var alone = await world.People.RefusalAsync(curator, "UPDATE content.item_text SET pseudonymized_text = sanitized_text");
        var withoutEvent = await world.People.RefusalAsync(curator, "UPDATE content.item_text SET pseudonymized_text = sanitized_text", confirm);
        var more = await world.People.RefusalAsync(curator, "UPDATE content.item_text SET pseudonymized_text = sanitized_text, sanitized_text = pseudonymized_text", recorded);
        var taken = await world.People.RefusalAsync(curator, "UPDATE content.item_text SET pseudonymized_text = NULL", recorded);

        Assert.Equal(["CE004:", "CE004:", "CE004:", "CE004:"], [alone, withoutEvent, more, taken]);
        Assert.Equal((Text, "open"), (await world.TextAsync(), await world.StatesAsync()));
    }
}
