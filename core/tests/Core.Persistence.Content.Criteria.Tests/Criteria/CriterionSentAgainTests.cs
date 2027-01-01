using Core.Persistence.Content.Criteria;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Criteria;

/// <summary>A new decision sent more than once by who takes it is one decision, with one confirmation; what differs in a text, in who decides or in being in force is another decision.</summary>
[Trait("Category", "Database")]
public sealed class CriterionSentAgainTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.criterion_decision";
    private const string Confirmations = "SELECT count(*) FROM public.custody_event WHERE step = 'free_text_confirmed'";

    private static readonly CriterionDraft Taken = new("zqx-pergunta", "zqx-decisao", "zqx-motivo");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(true, 1L)]
    [InlineData(false, 0L)]
    public async Task NewDecisionSentTwiceAtOnceIsRecordedOnce(bool confirmed, long confirmations)
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Taken with { Confirmed = confirmed };

        var outcomes = await Contention.WhileHeldAsync(
            world,
            () => Task.WhenAll(world.Criteria.RecordAsync(1, Curator, draft, Token), world.Criteria.RecordAsync(1, Curator, draft, Token)),
            "LOCK TABLE content.criterion_decision IN SHARE MODE",
            "SELECT 1",
            sessions: 2);

        Assert.Equal([CriterionOutcome.Recorded, CriterionOutcome.AlreadyRecorded], outcomes.Order());
        Assert.Equal((1L, confirmations), (await world.InDomainAsync(1, Count), await world.ScalarAsync(Confirmations)));
    }

    [DatabaseFact]
    public async Task DecisionSentAgainWithOtherSpacesAroundIsTheSame()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Taken);

        var again = await world.Criteria.RecordAsync(1, Curator, new CriterionDraft(" zqx-pergunta", "zqx-decisao ", " zqx-motivo "), Token);

        Assert.Equal((CriterionOutcome.AlreadyRecorded, 1L), (again, await world.InDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData("zqx-mudado", "zqx-decisao", "zqx-motivo")]
    [InlineData("zqx-pergunta", "zqx-mudado", "zqx-motivo")]
    [InlineData("zqx-pergunta", "zqx-decisao", "zqx-mudado")]
    public async Task DecisionWithOneTextChangedIsAnother(string question, string decision, string reason)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Taken);

        await RecordedAsync(world, new CriterionDraft(question, decision, reason));

        Assert.Equal(2L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task SameDecisionByAnotherPersonIsAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Taken);
        await world.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-b', 'Curadoria do acervo')");
        var other = await world.PersonAsync("zqx-curator-b");
        await SeededGrants.GrantAsync(world.Database, other, "zqx-domain-a", "Curadoria do acervo");

        var outcome = await world.Criteria.RecordAsync(1, other, Taken, Token);

        Assert.Equal((CriterionOutcome.Recorded, 2L), (outcome, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task DecisionThatWasReplacedIsRecordedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Taken);
        await RecordedAsync(world, Taken with { Decision = "zqx-mudado", Replaces = 1 });

        await RecordedAsync(world, Taken);

        Assert.Equal(3L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task DecisionThatCannotBeOpenedDoesNotStopANewOne()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.InDomainAfterAsync(
            $"SELECT set_config('app.actor', 'person:{Curator}', true)",
            1,
            "WITH written AS (INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by) "
            + $"VALUES (1, '\\x01', '\\x01', '\\x01', 1, '\\x01', {Curator}) RETURNING id) "
            + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + $"SELECT {Curator}, false, 'criterion_decision', w.id, 'criterion_decided', 'administrative_act' FROM written w");

        await RecordedAsync(world, Taken);

        Assert.Equal(2L, await world.InDomainAsync(1, Count));
    }

    private static async Task RecordedAsync(ContentWorld world, CriterionDraft draft) =>
        Assert.Equal(CriterionOutcome.Recorded, await world.Criteria.RecordAsync(1, Curator, draft, Token));
}
