using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Criteria;

/// <summary>
/// The record of the decisions of criterion: it only grows, an incomplete decision is not written, only the curation of the domain decides, the decisions in force at the moment of an
/// annotation are read exactly, the one replaced stays with the one that replaced it, and the texts are sealed.
/// </summary>
[Trait("Category", "Database")]
public sealed class CriterionDecisionsTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.criterion_decision";

    private static readonly CriterionDraft First = new("zqx-pergunta-1", "zqx-decisao-1", "zqx-razao-1");
    private static readonly CriterionDraft Second = new("zqx-pergunta-2", "zqx-decisao-2", "zqx-razao-2");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("UPDATE content.criterion_decision SET question = '\\x01'::bytea")]
    [InlineData("UPDATE content.criterion_decision SET decision = '\\x01'::bytea")]
    [InlineData("UPDATE content.criterion_decision SET rationale = '\\x01'::bytea")]
    [InlineData("UPDATE content.criterion_decision SET decided_by = 1")]
    [InlineData("UPDATE content.criterion_decision SET decided_at = decided_at - interval '1 day'")]
    [InlineData("UPDATE content.criterion_decision SET replaces = 1 WHERE id = 2")]
    [InlineData("DELETE FROM content.criterion_decision")]
    [InlineData("TRUNCATE content.criterion_decision")]
    public async Task CriterionCannotBeChanged(string change)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second);
        var before = await ReadAsync(world, at: null);

        var byTheApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, change));
        var byTheOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, change));

        Assert.Equal((PostgresErrorCodes.InsufficientPrivilege, "CE006"), (byTheApplication.SqlState, byTheOwner.SqlState));
        Assert.Equal(before, await ReadAsync(world, at: null));
    }

    [DatabaseFact]
    public async Task KeyIsWrappedAgainOnlyWithItsEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, "UPDATE content.criterion_decision SET dek_wrapped = '\\x01'::bytea"));

        Assert.Equal("CE005", refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData(" ", "zqx-decisao", "zqx-razao")]
    [InlineData("zqx-pergunta", null, "zqx-razao")]
    [InlineData("zqx-pergunta", "zqx-decisao", null)]
    [InlineData("zqx-pergunta", "zqx-decisao", "  ")]
    public async Task EntryWithoutReasonIsRefused(string? question, string? decision, string? reason)
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcome = await world.Criteria.RecordAsync(1, Curator, new CriterionDraft(question, decision, reason), Token);

        Assert.Equal((CriterionOutcome.Incomplete, 0L), (outcome, await world.InDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData("question")]
    [InlineData("decision")]
    [InlineData("rationale")]
    [InlineData("decided_by")]
    [InlineData("decided_at")]
    public async Task DatabaseRequiresEveryPartOfTheEntry(string column)
    {
        await using var world = await ContentWorld.CreateAsync();

        var required = await world.ScalarAsync(
            "SELECT attnotnull FROM pg_catalog.pg_attribute WHERE attrelid = 'content.criterion_decision'::regclass AND attname = @column", ("column", column));

        Assert.True((bool)required!);
    }

    [DatabaseFact]
    public async Task OnlyTheCurationOfTheDomainDecides()
    {
        await using var world = await ContentWorld.CreateAsync();
        var annotates = await world.PersonAsync("zqx-active");

        var refused = await world.Criteria.RecordAsync(1, annotates, First, Token);

        Assert.Equal((CriterionOutcome.NotCuration, 0L), (refused, await world.InDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(Curator)]
    public async Task DatabaseRefusesADecisionOfWhoIsNotTheCuratorActing(long author)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(
            1,
            "INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by) "
            + "VALUES (1, '\\x01'::bytea, '\\x01'::bytea, '\\x01'::bytea, 1, '\\x01'::bytea, @author)",
            ("author", author)));

        Assert.Equal(("CE007", "criterion_decided_by_the_curation"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task CriteriaInForceOnTheDateOfAnAnnotationAreExact()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second);
        var (item, _) = await ItemAsync(world, 1);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        var annotation = await SeededAnnotations.RecordAsync(world.DataSource, 1, 1, item);
        await RecordedAsync(world, new CriterionDraft("zqx-pergunta-1", "zqx-decisao-3", "zqx-razao-3", Replaces: 1));
        await RecordedAsync(world, new CriterionDraft("zqx-pergunta-4", "zqx-decisao-4", "zqx-razao-4"));
        var annotated = new DateTimeOffset((DateTime)(await world.InDomainAsync(1, "SELECT recorded_at FROM content.annotation WHERE id = @id", ("id", annotation)))!);

        var then = await ReadAsync(world, annotated);
        var now = await ReadAsync(world, at: null);

        Assert.Equal(["zqx-decisao-2", "zqx-decisao-1"], then.Select(decision => decision.Decision));
        Assert.All(then, decision => Assert.Null(decision.ReplacedBy));
        Assert.Equal(["zqx-decisao-4", "zqx-decisao-3", "zqx-decisao-2"], now.Where(decision => decision.ReplacedBy is null).Select(decision => decision.Decision));
    }

    [DatabaseFact]
    public async Task DecisionHoldsFromItsOwnMomentAndTheOneItReplacesUntilThen()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });
        var change = (await ReadAsync(world, at: null))[0].DecidedAt;

        var before = Assert.Single(await ReadAsync(world, change.AddMicroseconds(-1)));
        var since = await ReadAsync(world, change);

        Assert.Equal((1L, null), (before.Id, before.ReplacedBy));
        Assert.Equal([(2L, null), (1L, (long?)2L)], since.Select(decision => (decision.Id, decision.ReplacedBy?.Id)));
    }

    [DatabaseFact]
    public async Task ReplacedEntryStaysConsultable()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });

        var read = await ReadAsync(world, at: null);

        Assert.Equal(2, read.Count);
        var (replacing, replaced) = (read[0], read[1]);
        Assert.Equal((First.Question, First.Decision, First.Reason), (replaced.Question, replaced.Decision, replaced.Reason));
        Assert.Equal(new CriterionReference(replacing.Id, replacing.DecidedAt), replaced.ReplacedBy);
        Assert.Equal(new CriterionReference(replaced.Id, replaced.DecidedAt), replacing.Replaces);
        Assert.True(replaced.DecidedAt < replacing.DecidedAt);
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(99)]
    public async Task OnlyADecisionInForceInTheDomainIsReplaced(long replaced)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });
        Assert.Equal(CriterionOutcome.Recorded, await world.Criteria.RecordAsync(2, Curator, First, Token));

        var refused = await world.Criteria.RecordAsync(1, Curator, new CriterionDraft("zqx-p", "zqx-d", "zqx-r", replaced), Token);

        Assert.Equal((CriterionOutcome.NotInForce, 2L), (refused, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task OnlyOneOfTwoDecisionsSentTogetherReplacesTheSame()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        var outcomes = await RecordTogetherAsync(world, beforeLetGo: "SELECT 1", Second with { Replaces = 1 }, new CriterionDraft("zqx-p", "zqx-d", "zqx-r", Replaces: 1));

        Assert.Equal([CriterionOutcome.Recorded, CriterionOutcome.NotInForce], outcomes.Order());
        Assert.Equal(2L, await world.InDomainAsync(1, Count));
    }

    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "VALUES (3, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação')")]
    public async Task WhoLeavesTheCurationWhileTheDecisionIsWrittenRecordsNothing(string afterTheRevocation)
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcomes = await RecordTogetherAsync(
            world, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {Curator} AND domain_id = 1; {afterTheRevocation}", First);

        Assert.Equal([CriterionOutcome.NotCuration], outcomes);
        Assert.Equal(0L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheCuration()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync("REVOKE INSERT ON content.criterion_decision FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Criteria.RecordAsync(1, Curator, First, Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [DatabaseFact]
    public async Task SpacesAroundWhatWasTypedAreNotRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();

        await RecordedAsync(world, new CriterionDraft($"  {First.Question} ", $"\n{First.Decision}\n", $"\t{First.Reason}  "));

        var read = Assert.Single(await ReadAsync(world, at: null));
        Assert.Equal((First.Question, First.Decision, First.Reason), (read.Question, read.Decision, read.Reason));
    }

    [DatabaseFact]
    public async Task DecisionOfADomainIsNotReadInAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        Assert.Equal(0, (await world.Criteria.ReadAsync(ContentActor.Person(Curator), 2, at: null, Token))?.Count);
    }

    [DatabaseFact]
    public async Task CriterionTextIsSealed()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        using var withoutTheLabel = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var stored = (byte[])(await world.InDomainAsync(1, "SELECT question || decision || rationale || dek_wrapped FROM content.criterion_decision"))!;
        var closed = await new CriterionDecisions(world.DataSource, withoutTheLabel.Content).ReadAsync(world.Actor, 1, at: null, Token);

        Assert.DoesNotContain("zqx", Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Null(closed);
        Assert.Equal(First.Reason, Assert.Single(await ReadAsync(world, at: null)).Reason);
    }

    [DatabaseFact]
    public async Task DecisionWhoseEnvelopeCannotBeReadClosesTheReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.InDomainAfterAsync(
            $"SELECT set_config('app.actor', 'person:{Curator}', true)",
            1,
            "WITH written AS (INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by) "
            + $"VALUES (1, '\\x01', '\\x01', '\\x01', 1, '\\x01', {Curator}) RETURNING id) "
            + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + $"SELECT {Curator}, false, 'criterion_decision', w.id, 'criterion_decided', 'administrative_act' FROM written w");

        Assert.Null(await world.Criteria.ReadAsync(world.Actor, 1, at: null, Token));
    }

    [DatabaseFact]
    public async Task NothingIsDecidedWithTheChainBroken()
    {
        await using var world = await ContentWorld.CreateAsync();
        var annotates = await world.PersonAsync("zqx-active");
        await world.BreakTheChainAsync();

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => world.Criteria.RecordAsync(1, Curator, First, Token));
        Assert.Equal(CriterionOutcome.NotCuration, await world.Criteria.RecordAsync(1, annotates, First, Token));

        Assert.Equal(0L, await world.InDomainAsync(1, Count));
    }

    /// <summary>Sends the decisions while the table is held, so that each passed the check of who decides before any is written, and lets the table go after the statement given.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    private static async Task<CriterionOutcome[]> RecordTogetherAsync(ContentWorld world, string beforeLetGo, params CriterionDraft[] drafts)
    {
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand("LOCK TABLE content.criterion_decision IN SHARE MODE", holder, held))
        {
            _ = await hold.ExecuteNonQueryAsync(Token);
        }

        var recording = drafts.Select(draft => world.Criteria.RecordAsync(1, Curator, draft, Token)).ToList();
        await Contention.UntilSomeoneWaitsAsync(world, drafts.Length, [.. recording]);
        await using (var last = new NpgsqlCommand(beforeLetGo, holder, held))
        {
            _ = await last.ExecuteNonQueryAsync(Token);
        }

        await held.CommitAsync(Token);
        return await Task.WhenAll(recording);
    }

    private static async Task RecordedAsync(ContentWorld world, CriterionDraft draft) =>
        Assert.Equal(CriterionOutcome.Recorded, await world.Criteria.RecordAsync(1, Curator, draft, Token));

    private static async Task<IReadOnlyList<CriterionDecision>> ReadAsync(ContentWorld world, DateTimeOffset? at)
    {
        var read = await world.Criteria.ReadAsync(world.Actor, 1, at, Token);
        Assert.NotNull(read);
        return read;
    }
}
