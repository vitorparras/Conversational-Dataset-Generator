using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>What the database itself refuses of a doubt, whoever asks: one in the name of another, one changed beyond its answer and its key, and one written with the chain broken.</summary>
[Trait("Category", "Database")]
public sealed class GlossaryDoubtGuardsTests
{
    private const long Annotator = 1;
    private const long Curator = 3;
    private const string Term = "zqx-termo";
    private const string Immutable = "CE006";
    private const string Count = "SELECT count(*) FROM content.glossary_doubt";
    private const string Acting = "SELECT set_config('app.actor', 'person:' || @acting, true)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DoubtTermIsSealed()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.RaiseDoubtAsync(Term);
        using var withoutTheLabel = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var stored = (byte[])(await world.AsSuperuserInDomainAsync(1, "SELECT term || dek_wrapped FROM content.glossary_doubt"))!;
        var closed = await world.DoubtsWith(withoutTheLabel).ReadOpenAsync(ContentActor.Person(Curator), 1, Token);

        Assert.DoesNotContain("zqx", Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Null(closed);
    }

    [DatabaseFact]
    public async Task DoubtWhoseKeyWasDeclaredLostClosesTheReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.RaiseDoubtAsync(Term);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));

        var declared = await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);

        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        Assert.Null(await world.Doubts.ReadOpenAsync(ContentActor.Person(Curator), 1, Token));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.glossary_doubt SET term = '\\x01'::bytea", Immutable)]
    [InlineData("UPDATE content.glossary_doubt SET item_id = item_id + 1", Immutable)]
    [InlineData("UPDATE content.glossary_doubt SET raised_by = 3", Immutable)]
    [InlineData("UPDATE content.glossary_doubt SET raised_at = raised_at - interval '1 day'", Immutable)]
    [InlineData("UPDATE content.glossary_doubt SET term = NULL, dek_epoch = NULL, dek_wrapped = NULL, answered_by = 1", Immutable)]
    [InlineData("DELETE FROM content.glossary_doubt", Immutable)]
    [InlineData("TRUNCATE content.glossary_doubt", Immutable)]
    [InlineData("UPDATE content.glossary_doubt SET dek_wrapped = '\\x01'::bytea", "CE005")]
    [InlineData("UPDATE content.glossary_doubt SET dek_epoch = 2", "CE005")]
    [InlineData("UPDATE content.glossary_doubt SET term = NULL", PostgresErrorCodes.CheckViolation)]
    [InlineData("UPDATE content.glossary_doubt SET answered_by = 1", "CE007")]
    public async Task DoubtChangesOnlyByItsAnswerItsKeyAndItsText(string statement, string refusal)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.RaiseDoubtAsync(Term);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(refusal, refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.glossary_doubt SET answered_by = NULL")]
    [InlineData("UPDATE content.glossary_doubt SET answered_by = 2")]
    public async Task DoubtIsAnsweredOnce(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        var doubt = await world.RaiseDoubtAsync(Term);
        foreach (var (meaning, answers) in new (string, long[])[] { ("zqx-sentido", [doubt]), ("zqx-outro-sentido", []) })
        {
            var draft = new GlossaryDraft(Term, meaning, "zqx-contexto", "zqx-exemplo") { Answers = answers };
            Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, draft, Token)).Outcome);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(Immutable, refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData(Annotator, Curator, true)]
    [InlineData(Curator, Curator, true)]
    [InlineData(Annotator, Annotator, false)]
    public async Task DoubtIsRaisedWithItsTermByWhoAnnotatesInTheirOwnName(long acting, long author, bool withTheTerm)
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(
            Acting,
            1,
            "INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by) "
            + "VALUES (1, @item, CASE WHEN @term THEN '\\x01'::bytea END, CASE WHEN @term THEN 1 END, CASE WHEN @term THEN '\\x01'::bytea END, @author)",
            ("acting", acting), ("item", item), ("author", author), ("term", withTheTerm)));

        Assert.Equal(("CE007", "glossary_doubt_by_who_annotates"), (refused.SqlState, refused.ConstraintName));
    }

    private const string GiveTheCuration =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "VALUES (1, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Curadoria do acervo')";

    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(GiveTheCuration)]
    public async Task WhoLeftTheAnnotationRaisesNoDoubt(string afterTheRevocation)
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        var doubt = new NewGlossaryDoubt(item, await world.ClearanceAsync(item), Term);
        var before = await world.Doubts.MayRaiseAsync(1, Annotator, Token);
        await world.Database.RunAsOwnerAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {Annotator} AND domain_id = 1", afterTheRevocation);

        var outcome = await world.Doubts.RaiseAsync(1, Annotator, doubt, Token);

        Assert.Equal((true, false), (before, await world.Doubts.MayRaiseAsync(1, Annotator, Token)));
        Assert.Equal(GlossaryDoubtOutcome.NotAnnotation, outcome);
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    // The doubt reads one snapshot, taken before the change: the check and the trigger of the table see the same function, and the doubt counts as raised before it.
    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(GiveTheCuration)]
    public async Task DoubtUnderWayWhenTheAnnotationIsLostIsRaisedAsBeforeTheLoss(string afterTheRevocation)
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        var doubt = new NewGlossaryDoubt(item, await world.ClearanceAsync(item), Term);

        var outcome = await Contention.WhileHeldAsync(
            world, () => world.Doubts.RaiseAsync(1, Annotator, doubt, Token), "LOCK TABLE content.glossary_doubt IN SHARE MODE",
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {Annotator} AND domain_id = 1; {afterTheRevocation}");

        Assert.Equal((GlossaryDoubtOutcome.Raised, false), (outcome, await world.Doubts.MayRaiseAsync(1, Annotator, Token)));
        Assert.Equal(1L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task DoubtIsBornOpen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(
            1,
            "INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by, answered_by) VALUES (1, @item, '\\x01', 1, '\\x01', 1, 1)",
            ("item", item)));

        Assert.Equal(("CE007", "glossary_doubt_by_who_annotates"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task ApplicationNeverWritesTheTermAgain()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, "UPDATE content.glossary_doubt SET term = NULL"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheAnnotation()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        var doubt = new NewGlossaryDoubt(item, await world.ClearanceAsync(item), Term);
        await world.Database.RunAsOwnerAsync("REVOKE INSERT ON content.glossary_doubt FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Doubts.RaiseAsync(1, Annotator, doubt, Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [DatabaseFact]
    public async Task NothingIsWrittenWithTheChainBroken()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        var doubt = new NewGlossaryDoubt(item, await world.ClearanceAsync(item), Term);
        await world.BreakTheChainAsync();

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => world.Doubts.RaiseAsync(1, Annotator, doubt, Token));

        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task DoubtThatAlwaysConflictsIsNotRaised()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_doubt_conflicts() RETURNS trigger LANGUAGE plpgsql AS $f$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '40001'; END $f$; "
            + "CREATE TRIGGER zqx_doubt_conflicts BEFORE INSERT ON content.glossary_doubt FOR EACH ROW EXECUTE FUNCTION public.zqx_doubt_conflicts()");

        var outcome = await world.Doubts.RaiseAsync(1, Annotator, new(item, await world.ClearanceAsync(item), Term), Token);

        Assert.Equal((GlossaryDoubtOutcome.NotRaised, 0L), (outcome, await world.AsSuperuserInDomainAsync(1, Count)));
    }
}
