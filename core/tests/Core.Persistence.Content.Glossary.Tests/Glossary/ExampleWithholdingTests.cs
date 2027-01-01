using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The examples written before the material came in are looked for in it: the one found is withheld from every reading from then on, once, by an event of the system that says neither the example nor
/// the item; the ones not found stay as they are, and one that cannot be opened to be looked for withholds nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class ExampleWithholdingTests
{
    private const long Curator = 3;
    private const string Rows = "SELECT string_agg(concat_ws(':', id, glossary_entry_id, taxonomy_version, category), ',' ORDER BY id) FROM content.example_withheld";
    private const string Events =
        "SELECT string_agg(concat_ws(':', item_kind, item_id, step, reason, actor_system, reference), ',' ORDER BY sequence) FROM public.custody_event WHERE step = 'example_withheld'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("antes  Exemplo\nZQX um depois")]
    [InlineData("exemplo zqx um")]
    public async Task ExampleIsWithheldWhenTheMaterialArrives(string text)
    {
        await using var world = await ContentWorld.CreateAsync();
        await WriteAsync(world, "exemplo zqx um");
        await WriteAsync(world, "exemplo zqx dois");

        await WithholdAsync(world, taxonomy: null, "outro texto zqx", text);

        var entries = await world.Glossary.ReadAsync(ContentActor.Person(Curator), 1, Token);
        Assert.NotNull(entries);
        Assert.Equal([("exemplo zqx dois", false), (string.Empty, true)], entries.Select(entry => (entry.Example, entry.ExampleWithheld)));
    }

    [DatabaseFact]
    public async Task ExampleOfACategoryIsWithheldInTheVersionInForceAndInNoOther()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var versions = new TaxonomyVersions(world.DataSource);

        await WithholdAsync(world, Taxonomy, "um exemplo zqx da categoria inteiro");

        Assert.Equal(["zqx-cat-a"], await versions.WithheldAsync(ContentActor.Person(Curator), 1, SeededAnnotations.Version, Token));
        Assert.Empty(await versions.WithheldAsync(ContentActor.Person(Curator), 1, "zqx-outra", Token));
    }

    [DatabaseFact]
    public async Task WithholdingTellsNeitherTheExampleNorTheItem()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await WriteAsync(world, "exemplo zqx um");

        await WithholdAsync(world, Taxonomy, "exemplo zqx um e exemplo zqx da categoria");

        Assert.Equal($"1:1,2:{SeededAnnotations.Version}:zqx-cat-a", await world.InDomainAsync(1, Rows));
        Assert.Equal("domain:1:example_withheld:administrative_act:t:exemplo/1,domain:1:example_withheld:administrative_act:t:exemplo/2", await world.ScalarAsync(Events));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.custody_event e WHERE step = 'example_withheld' AND e::text ~* 'zqx'"));
        Assert.Equal(0L, await world.InDomainAsync(1, "SELECT count(*) FROM content.example_withheld w WHERE w::text ~* 'exemplo'"));
    }

    [DatabaseFact]
    public async Task ExampleAlreadyWithheldIsNotWithheldAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await WriteAsync(world, "exemplo zqx um");
        const string Text = "exemplo zqx um e exemplo zqx da categoria";
        await WithholdAsync(world, Taxonomy, Text);
        var (rows, events) = (await world.InDomainAsync(1, Rows), await world.ScalarAsync(Events));

        await WithholdAsync(world, Taxonomy, Text);

        Assert.Equal((rows, events), (await world.InDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

    [DatabaseFact]
    public async Task MaterialWithoutAnyExampleWithholdsNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await WriteAsync(world, "exemplo zqx um");

        await WithholdAsync(world, Taxonomy, "exemplo zqx", "um");

        Assert.Equal((object)DBNull.Value, await world.InDomainAsync(1, Rows) ?? DBNull.Value);
    }

    [DatabaseFact]
    public async Task ExampleThatDoesNotOpenWithholdsNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await WriteAsync(world, "exemplo zqx um");
        using var without = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ExampleWithholding(world.DataSource, without.Content).WithholdAsync(1, Taxonomy, ["exemplo zqx da categoria"], Token));

        Assert.Equal("An example of the glossary could not be opened to be looked for in the material.", refused.Message);
        Assert.Equal((object)DBNull.Value, await world.InDomainAsync(1, Rows) ?? DBNull.Value);
    }

    [DatabaseFact]
    public async Task ExampleUnderAKeyDeclaredLostStopsNoMaterial()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await WriteAsync(world, "exemplo zqx um");
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        var declared = await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);
        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        using var without = SyntheticCustody.Holding("mapa-reversao/1/v1");

        await new ExampleWithholding(world.DataSource, without.Content).WithholdAsync(1, Taxonomy, ["exemplo zqx um e exemplo zqx da categoria"], Token);

        Assert.Equal($"1:{SeededAnnotations.Version}:zqx-cat-a", await world.InDomainAsync(1, Rows));
    }

    /// <summary>The withholding waits for the check that has the turn, and sees the entry written meanwhile.</summary>
    [DatabaseFact]
    public async Task EntryWrittenBeforeTheTurnOfTheWithholdingIsWithheld()
    {
        await using var world = await ContentWorld.CreateAsync();
        await using var other = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GlossaryCheck), 1, Token);
        await ExampleTurn.TakeAsync(other.AsCustodyScope(), 1, Token);

        var withholding = WithholdAsync(world, taxonomy: null, "exemplo zqx um");
        await Contention.UntilSomeoneWaitsAsync(world, writing: withholding);
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, new GlossaryDraft("termo", "sentido", "contexto", "exemplo zqx um"), Token)).Outcome);
        await other.CommitAsync(Token);
        await withholding;

        Assert.EndsWith(":1", Assert.IsType<string>(await world.InDomainAsync(1, Rows)), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConflictWithAnotherWriterOfTheChainIsTriedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await WriteAsync(world, "exemplo zqx um");
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "example_withheld", 2, "40001");

        await WithholdAsync(world, taxonomy: null, "exemplo zqx um");

        Assert.EndsWith(":1", Assert.IsType<string>(await world.InDomainAsync(1, Rows)), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConflictThatDoesNotPassWithholdsNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        await WriteAsync(world, "exemplo zqx um");
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "example_withheld", 99, "40001");

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => WithholdAsync(world, taxonomy: null, "exemplo zqx um"));

        Assert.Equal(((object)DBNull.Value, 10L), (await world.InDomainAsync(1, Rows) ?? DBNull.Value, await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.example_withheld SET withheld_at = clock_timestamp()")]
    [InlineData("DELETE FROM content.example_withheld")]
    [InlineData("TRUNCATE content.example_withheld")]
    public async Task ExampleWithheldNeverChanges(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        await WriteAsync(world, "exemplo zqx um");
        await WithholdAsync(world, taxonomy: null, "exemplo zqx um");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task ExampleIsWithheldOnlyWithItsEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await WriteAsync(world, "exemplo zqx um");

        var refused = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GlossaryCheck), 1, Token);
            await using var insert = transaction.CreateCommand("INSERT INTO content.example_withheld (domain_id, glossary_entry_id) VALUES (1, 1)");
            _ = await insert.ExecuteNonQueryAsync(Token);
            await transaction.CommitAsync(Token);
        });

        Assert.Equal("CE005", refused.SqlState);
    }

    private static TaxonomyExamples Taxonomy =>
        new(SeededAnnotations.Version, [new CategoryExample("zqx-cat-a", "exemplo zqx da categoria"), new CategoryExample("zqx-cat-b", "exemplo zqx ausente"), new CategoryExample("zqx-cat-b", " ")]);

    private static async Task WriteAsync(ContentWorld world, string example)
    {
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, new GlossaryDraft("termo", "sentido", "contexto", example), Token)).Outcome);
        await world.CheckGlossaryAsync();
    }

    private static Task WithholdAsync(ContentWorld world, TaxonomyExamples? taxonomy, params string[] texts) =>
        new ExampleWithholding(world.DataSource, world.Content).WithholdAsync(1, taxonomy, texts, Token);
}
