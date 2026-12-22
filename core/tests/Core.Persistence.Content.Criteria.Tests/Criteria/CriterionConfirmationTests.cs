using Core.Persistence.Content.Criteria;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Criteria;

/// <summary>
/// The confirmation that a decision of criterion has no personal data is an event of who decided, kept in the same writing as the decision, so that neither exists without the other.
/// </summary>
[Trait("Category", "Database")]
public sealed class CriterionConfirmationTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.criterion_decision";

    private const string Confirmations =
        "SELECT string_agg(concat_ws(':', item_kind, item_id, reason, actor_system, actor_person_id, reference), ',') FROM public.custody_event WHERE step = 'free_text_confirmed'";

    private const string Confirmed = "domain:1:administrative_act:f:3";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ConfirmationIsAnEventOfWhoWroteAboutTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcome = await RecordAsync(world, confirmed: true);

        Assert.Equal((CriterionOutcome.Recorded, Confirmed), (outcome, await world.ScalarAsync(Confirmations)));
    }

    [DatabaseFact]
    public async Task WritingWithNothingConfirmedLeavesNoConfirmation()
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcome = await RecordAsync(world, confirmed: false);

        Assert.Equal((CriterionOutcome.Recorded, (object)DBNull.Value), (outcome, await world.ScalarAsync(Confirmations) ?? DBNull.Value));
    }

    [DatabaseFact]
    public async Task ConfirmationThatMeetsAnotherWriterOfTheChainIsRecordedOnceWithTheText()
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcome = await Contention.WhileHeldAsync(
            world,
            () => RecordAsync(world, confirmed: true),
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) VALUES (3, false, 'domain', 1, 'glossary_example_refused', 'administrative_act')",
            "SELECT 1");

        Assert.Equal((CriterionOutcome.Recorded, Confirmed, 1L), (outcome, await world.ScalarAsync(Confirmations), await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task NothingIsWrittenWhenTheChainDoesNotTakeTheConfirmation()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "free_text_confirmed", 99, PostgresErrorCodes.SerializationFailure);

        var refused = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => RecordAsync(world, confirmed: true));

        Assert.Equal("A confirmação do texto não entrou na cadeia de custódia; nada foi gravado.", refused.Message);
        Assert.Equal((0L, 10L), (await world.InDomainAsync(1, Count), await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    private static Task<CriterionOutcome> RecordAsync(ContentWorld world, bool confirmed) =>
        world.Criteria.RecordAsync(1, Curator, new CriterionDraft("zqx-pergunta", "zqx-decisao", "zqx-razao") { Confirmed = confirmed }, Token);
}
