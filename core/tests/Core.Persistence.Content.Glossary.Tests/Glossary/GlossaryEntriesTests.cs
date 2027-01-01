using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The glossary of a domain: an entry is dated by the database and never changes, an incomplete one is not written, the two meanings come with what tells them apart, only the curation
/// of the domain writes, the one replaced stays with the one that replaced it, and the texts are sealed.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryEntriesTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.glossary_entry WHERE domain_id = 1";

    private static readonly GlossaryDraft First = new("zqx-termo-1", "zqx-sentido-1", "zqx-contexto-1", "zqx-exemplo-1");
    private static readonly GlossaryDraft Second = new("zqx-termo-2", "zqx-sentido-2", "zqx-contexto-2", "zqx-exemplo-2") { CommonMeaning = "zqx-comum-2", Distinction = "zqx-distincao-2" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("UPDATE content.glossary_entry SET term = '\\x01'::bytea")]
    [InlineData("UPDATE content.glossary_entry SET meaning = '\\x01'::bytea")]
    [InlineData("UPDATE content.glossary_entry SET usage_context = '\\x01'::bytea")]
    [InlineData("UPDATE content.glossary_entry SET example = '\\x01'::bytea")]
    [InlineData("UPDATE content.glossary_entry SET common_meaning = '\\x01'::bytea, distinction = '\\x01'::bytea")]
    [InlineData("UPDATE content.glossary_entry SET written_by = 1")]
    [InlineData("UPDATE content.glossary_entry SET written_at = written_at - interval '1 day'")]
    [InlineData("UPDATE content.glossary_entry SET replaces = 1 WHERE id = 2")]
    [InlineData("DELETE FROM content.glossary_entry")]
    [InlineData("TRUNCATE content.glossary_entry CASCADE")]
    public async Task EntryIsDatedAndOnlyGrows(string change)
    {
        await using var world = await ContentWorld.CreateAsync();
        var start = await MomentAsync(world);
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second);
        var before = await ReadAsync(world);

        var byTheApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, change));
        var byTheOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, change));

        Assert.Equal((PostgresErrorCodes.InsufficientPrivilege, "CE006"), (byTheApplication.SqlState, byTheOwner.SqlState));
        Assert.Equal(before, await ReadAsync(world));
        Assert.All(before, entry => Assert.InRange(entry.WrittenAt, start, DateTimeOffset.MaxValue));
        Assert.True(before[1].WrittenAt < before[0].WrittenAt);
    }

    [DatabaseFact]
    public async Task KeyIsWrappedAgainOnlyWithItsEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, "UPDATE content.glossary_entry SET dek_wrapped = '\\x01'::bytea"));

        Assert.Equal("CE005", refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData(" ", "s", "c", "e", null, null)]
    [InlineData("t", null, "c", "e", null, null)]
    [InlineData("t", "s", "  ", "e", null, null)]
    [InlineData("t", "s", "c", null, null, null)]
    [InlineData("t", "s", "c", "e", "comum", " ")]
    [InlineData("t", "s", "c", "e", null, "distincao")]
    public async Task IncompleteEntryIsRefused(string? term, string? meaning, string? context, string? example, string? common, string? distinction)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await world.Glossary.RecordAsync(
            1, Curator, new GlossaryDraft(term, meaning, context, example) { CommonMeaning = common, Distinction = distinction }, Token);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.Incomplete), 0L), (refused, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData("term")]
    [InlineData("meaning")]
    [InlineData("usage_context")]
    [InlineData("example")]
    [InlineData("written_by")]
    [InlineData("written_at")]
    public async Task DatabaseRequiresEveryPartOfTheEntry(string column)
    {
        await using var world = await ContentWorld.CreateAsync();

        var required = await world.ScalarAsync(
            "SELECT attnotnull FROM pg_catalog.pg_attribute WHERE attrelid = 'content.glossary_entry'::regclass AND attname = @column", ("column", column));

        Assert.True((bool)required!);
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DatabaseRefusesACommonMeaningWithoutItsDistinctionAndTheReverse(bool common)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => InsertByHandAsync(world, Curator, Curator, common, distinction: !common));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "glossary_entry_senses_are_told_apart"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task OnlyTheCurationOfTheDomainWrites()
    {
        await using var world = await ContentWorld.CreateAsync();
        var annotates = await world.PersonAsync("zqx-active");

        var refused = await world.Glossary.RecordAsync(1, annotates, First, Token);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.NotCuration), 0L), (refused, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData(1, 1)]
    [InlineData(1, Curator)]
    [InlineData(Curator, 1)]
    public async Task DatabaseRefusesAnEntryOfWhoIsNotTheCuratorActing(long actor, long author)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => InsertByHandAsync(world, actor, author));

        Assert.Equal(("CE007", "glossary_entry_written_by_the_curation"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task ReplacedEntryStaysConsultable()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });

        var read = await ReadAsync(world);

        Assert.Equal(2, read.Count);
        var (replacing, replaced) = (read[0], read[1]);
        Assert.Equal((First.Term, First.Meaning, First.Context, First.Example, null, null), Texts(replaced));
        Assert.Equal((Second.Term, Second.Meaning, Second.Context, Second.Example, Second.CommonMeaning, Second.Distinction), Texts(replacing));
        Assert.Equal((null, new GlossaryReference(replacing.Id, replacing.WrittenAt)), (replaced.Replaces, replaced.ReplacedBy));
        Assert.Equal((new GlossaryReference(replaced.Id, replaced.WrittenAt), null), (replacing.Replaces, replacing.ReplacedBy));
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(99)]
    public async Task OnlyAnEntryInForceInTheDomainIsReplaced(long replaced)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(2, Curator, First, Token)).Outcome);

        var refused = await world.Glossary.RecordAsync(1, Curator, First with { Replaces = replaced }, Token);

        Assert.Equal((GlossaryOutcome.NotInForce, 2L), (refused.Outcome, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task EntryLeavesTheAnnotationsMadeBeforeItAsTheyWere()
    {
        const string Made = "SELECT a::text || '|' || (SELECT count(*) FROM content.annotation_stale) FROM content.annotation a";
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto zqx"), Token);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, await world.PersonAsync("zqx-active"), item);
        var before = Assert.IsType<string>(await world.AsSuperuserInDomainAsync(1, Made));

        await RecordedAsync(world, First);
        await RecordedAsync(world, Second with { Replaces = 1 });

        Assert.EndsWith("|0", before, StringComparison.Ordinal);
        Assert.Equal(before, await world.AsSuperuserInDomainAsync(1, Made));
    }

    [DatabaseFact]
    public async Task EntryOfADomainIsNotReadInAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        Assert.Equal(0, (await world.Glossary.ReadAsync(ContentActor.Person(Curator), 2, Token))?.Count);
    }

    [DatabaseFact]
    public async Task EntryTextIsSealed()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Second);
        using var withoutTheLabel = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var stored = (byte[])(await world.InDomainAsync(
            1, "SELECT term || meaning || usage_context || example || common_meaning || distinction || dek_wrapped FROM content.glossary_entry"))!;
        var closed = await world.GlossaryWith(withoutTheLabel).ReadAsync(world.Actor, 1, Token);

        Assert.DoesNotContain("zqx", Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Null(closed);
        Assert.Equal(Second.Distinction, Assert.Single(await ReadAsync(world)).Distinction);
    }

    [DatabaseFact]
    public async Task EntryWhoseKeyWasDeclaredLostClosesTheReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));

        var declared = await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);

        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        Assert.Null(await world.Glossary.ReadAsync(world.Actor, 1, Token));
    }

    [DatabaseFact]
    public async Task SpacesAroundEachTextAreNotRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();

        await RecordedAsync(world, new GlossaryDraft(" t ", "\ts", "c\n", "  zqx um  ") { CommonMeaning = " comum ", Distinction = " distincao " });

        Assert.Equal(("t", "s", "c", "zqx um", "comum", "distincao"), Texts(Assert.Single(await ReadAsync(world))));
    }

    [DatabaseFact]
    public async Task EntryReplacedByTwoAtOnceIsReplacedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, First);

        var recordings = await Task.WhenAll(
            world.Glossary.RecordAsync(1, Curator, Second with { Replaces = 1 }, Token), world.Glossary.RecordAsync(1, Curator, Second with { Replaces = 1 }, Token));

        Assert.Equal([GlossaryOutcome.Recorded, GlossaryOutcome.NotInForce], recordings.Select(recording => recording.Outcome).Order());
        Assert.Equal(2L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task EntryWhoseEnvelopeCannotBeReadClosesTheReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await InsertByHandAsync(world, Curator, Curator);

        Assert.Null(await world.Glossary.ReadAsync(ContentActor.Person(Curator), 1, Token));
    }

    [DatabaseFact]
    public async Task NothingIsWrittenWithTheChainBroken()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.BreakTheChainAsync();

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => world.Glossary.RecordAsync(1, Curator, First, Token));

        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    private static Task<object?> InsertByHandAsync(ContentWorld world, long actor, long author, bool common = false, bool distinction = false) =>
        world.InDomainAfterAsync(
            "SELECT set_config('app.actor', 'person:' || @acting, true)",
            1,
            "WITH written AS (INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, common_meaning, distinction, dek_epoch, dek_wrapped, written_by) "
            + "VALUES (1, '\\x01', '\\x01', '\\x01', '\\x01', CASE WHEN @common THEN '\\x01'::bytea END, CASE WHEN @distinction THEN '\\x01'::bytea END, 1, '\\x01', @author) RETURNING id) "
            + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + "SELECT @author, false, 'glossary_entry', w.id, 'glossary_entry_written', 'administrative_act' FROM written w",
            ("acting", actor), ("author", author), ("common", common), ("distinction", distinction));

    private static (string, string, string, string, string?, string?) Texts(GlossaryEntry entry) =>
        (entry.Term, entry.Meaning, entry.Context, entry.Example, entry.CommonMeaning, entry.Distinction);

    private static async Task<DateTimeOffset> MomentAsync(ContentWorld world) => new((DateTime)(await world.ScalarAsync("SELECT clock_timestamp()"))!);

    /// <summary>The entry recorded and checked, so that it holds and who annotates sees it.</summary>
    private static async Task RecordedAsync(ContentWorld world, GlossaryDraft draft)
    {
        Assert.Equal(new GlossaryRecording(GlossaryOutcome.Recorded), await world.Glossary.RecordAsync(1, Curator, draft, Token));
        await world.CheckGlossaryAsync();
    }

    private static async Task<IReadOnlyList<GlossaryEntry>> ReadAsync(ContentWorld world)
    {
        var read = await world.Glossary.ReadAsync(world.Actor, 1, Token);
        Assert.NotNull(read);
        return read;
    }
}
