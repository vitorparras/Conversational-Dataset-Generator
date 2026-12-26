using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The versions of the taxonomy the start loads (#120): each written once per domain and never changed, the same file loaded at every start keeping one row, and the same version
/// with another content refused for every domain, so that one refused domain writes none.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyVersionTests
{
    private const string WrittenOnce = "CE006";
    private const string Count = "SELECT count(*) FROM content.taxonomy_version";
    private static readonly string DigestA = new('a', 64);
    private static readonly string DigestB = new('b', 64);

    [DatabaseFact]
    public async Task TaxonomyVersionIsImmutable()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(1, "ensaio-1", DigestA)], TestContext.Current.CancellationToken));

        var updated = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, "UPDATE content.taxonomy_version SET version = 'ensaio-2'"));
        var deleted = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, "DELETE FROM content.taxonomy_version"));
        // With the cascade, the annotations that name a version cannot hold the truncation back before the trigger of the version refuses it.
        var truncated = await Assert.ThrowsAsync<PostgresException>(() => world.ScalarAsync("TRUNCATE content.taxonomy_version CASCADE"));
        var changed = await versions.RecordAsync([Row(1, "ensaio-1", DigestB)], TestContext.Current.CancellationToken);

        Assert.Equal([WrittenOnce, WrittenOnce, WrittenOnce], [updated.SqlState, deleted.SqlState, truncated.SqlState]);
        Assert.Contains("a versão 'ensaio-1' já foi carregada com outro conteúdo", changed, StringComparison.Ordinal);
        Assert.Equal(
            ("ensaio-1", DigestA, "zqx-cat-a\nzqx-cat-a/zqx-cat-a1", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente"),
            await ReadAsync(world, "SELECT version || '|' || digest || '|' || categories || '|' || axis_values || '|' || undecided_reasons FROM content.taxonomy_version"));
    }

    [DatabaseFact]
    public async Task SameFileLoadedTwiceKeepsOneVersion()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        TaxonomyVersionRow[] both = [Row(1, "ensaio-1", DigestA), Row(2, "ensaio-1", DigestB) with { AxisValues = null }];

        var first = await versions.RecordAsync(both, TestContext.Current.CancellationToken);
        var second = await versions.RecordAsync(both, TestContext.Current.CancellationToken);

        Assert.Equal((null, null), (first, second));
        Assert.Equal((1L, 1L), ((long)(await world.InDomainAsync(1, Count))!, (long)(await world.InDomainAsync(2, Count))!));
    }

    [DatabaseFact]
    public async Task AnotherVersionWaitsForTheCampaignToClose()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(1, "ensaio-1", DigestA)], TestContext.Current.CancellationToken));
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);

        var refused = await versions.RecordAsync([Row(1, "ensaio-2", DigestB)], TestContext.Current.CancellationToken);
        var same = await versions.RecordAsync([Row(1, "ensaio-1", DigestA), Row(2, "ensaio-2", DigestB)], TestContext.Current.CancellationToken);
        var kept = (long)(await world.InDomainAsync(1, Count))!;
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);
        var afterwards = await versions.RecordAsync([Row(1, "ensaio-2", DigestB)], TestContext.Current.CancellationToken);

        Assert.StartsWith("domínio 'zqx-dominio-1': há campanha aberta na versão 'ensaio-1' da taxonomia, e a versão 'ensaio-2'", refused, StringComparison.Ordinal);
        Assert.Equal((null, 1L, null), (same, kept, afterwards));
    }

    [DatabaseFact]
    public async Task OneRefusedDomainWritesNoVersionOfAnyDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(2, "ensaio-1", DigestA)], TestContext.Current.CancellationToken));

        var refused = await versions.RecordAsync([Row(1, "ensaio-1", DigestA), Row(2, "ensaio-1", DigestB)], TestContext.Current.CancellationToken);

        Assert.Contains("domínio 'zqx-dominio-2'", refused, StringComparison.Ordinal);
        Assert.Equal((0L, 1L), ((long)(await world.InDomainAsync(1, Count))!, (long)(await world.InDomainAsync(2, Count))!));
    }

    [DatabaseFact]
    public async Task BrokenChainWritesNoVersionAndTellsWhoeverOperatesWhy()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.BreakTheChainAsync();

        var refused = await new TaxonomyVersions(world.DataSource).RecordAsync([Row(1, "ensaio-1", DigestA)], TestContext.Current.CancellationToken);

        Assert.Equal("a cadeia de custódia está quebrada, e nenhuma versão nova da taxonomia é gravada até que seja verificada", refused);
        Assert.Equal(0L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task StartThatFindsTheSameFileBeingWrittenByAnotherKeepsOneVersion()
    {
        await using var world = await ContentWorld.CreateAsync();

        var second = await RecordWhileAnotherStartWritesAsync(world, Row(1, "ensaio-1", DigestA), Row(1, "ensaio-1", DigestA));

        Assert.Equal((null, 1L), (second, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task StartThatFindsTheVersionBeingWrittenByAnotherWithOtherContentIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();

        var second = await RecordWhileAnotherStartWritesAsync(world, Row(1, "ensaio-1", DigestA), Row(1, "ensaio-1", DigestB));

        Assert.Contains($"a versão 'ensaio-1' já foi carregada com outro conteúdo (sha256 {DigestA})", second, StringComparison.Ordinal);
        Assert.Equal(DigestA, await world.InDomainAsync(1, "SELECT digest FROM content.taxonomy_version"));
    }

    // Who annotates holds the version of the second domain and then asks for the chain: with the event of the first domain already in it, each would wait for the other.
    [DatabaseFact]
    public async Task VersionsOfEveryDomainAreHeldBeforeTheFirstEventGoesToTheChain()
    {
        const string held = "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '2', true); SELECT 1 FROM content.taxonomy_version FOR UPDATE";
        const string thenTheChain = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT id, false, 'person', id, 'access_refused', 'no_access_declared', 'zqx-rota' FROM public.person WHERE name = 'zqx-curator'";
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(1, "ensaio-1", DigestA), Row(2, "ensaio-1", DigestA)], TestContext.Current.CancellationToken));
        TaxonomyVersionRow[] both = [Row(1, "ensaio-2", DigestB) with { DeclaredChanges = "removed/zqx-cat-a" }, Row(2, "ensaio-2", DigestB)];

        var refused = await Contention.WhileHeldAsync(world, () => versions.RecordAsync(both, TestContext.Current.CancellationToken), held, thenTheChain);

        Assert.Null(refused);
        Assert.Equal((2L, 2L), ((long)(await world.InDomainAsync(1, Count))!, (long)(await world.InDomainAsync(2, Count))!));
        Assert.Equal(
            "access_refused,taxonomy_change_declared",
            await world.ScalarAsync("SELECT string_agg(step, ',' ORDER BY sequence) FROM public.custody_event WHERE step IN ('access_refused', 'taxonomy_change_declared')"));
    }

    // The screen of the taxonomy says since when the version is in force: the moment the start first wrote it, read by a person granted the domain, and nothing for a version or a
    // domain that has none.
    [DatabaseFact]
    public async Task LoadedAtIsTheMomentTheVersionWasFirstWritten()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(1, "ensaio-1", DigestA)], TestContext.Current.CancellationToken));
        var written = new DateTimeOffset((DateTime)(await world.InDomainAsync(1, "SELECT loaded_at FROM content.taxonomy_version"))!);
        var reader = ContentActor.Person(await world.PersonAsync("zqx-active"));

        var loaded = await versions.LoadedAtAsync(reader, 1, "ensaio-1", TestContext.Current.CancellationToken);
        var otherVersion = await versions.LoadedAtAsync(reader, 1, "ensaio-2", TestContext.Current.CancellationToken);
        var otherDomain = await versions.LoadedAtAsync(reader, 2, "ensaio-1", TestContext.Current.CancellationToken);

        Assert.Equal(written, loaded);
        Assert.Equal((null, null), (otherVersion, otherDomain));
    }

    private static TaxonomyVersionRow Row(int domain, string version, string digest) =>
        new(domain, $"zqx-dominio-{domain}", version, digest, "zqx-cat-a\nzqx-cat-a/zqx-cat-a1", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente");

    /// <summary>What the second start answers when it reads before the first one commits, and so waits for it to insert.</summary>
    private static async Task<string?> RecordWhileAnotherStartWritesAsync(ContentWorld world, TaxonomyVersionRow first, TaxonomyVersionRow second)
    {
        var token = TestContext.Current.CancellationToken;
        await using var writing = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.Taxonomy), first.DomainId, token);
        await using (var insert = writing.CreateCommand(ContentQueries.InsertTaxonomyVersion))
        {
            _ = insert.Parameters.AddWithValue("domain", first.DomainId);
            _ = insert.Parameters.AddWithValue("version", first.Version);
            _ = insert.Parameters.AddWithValue("digest", first.Digest);
            _ = insert.Parameters.AddWithValue("categories", first.Categories);
            _ = insert.Parameters.AddWithValue("axis_values", first.AxisValues!);
            _ = insert.Parameters.AddWithValue("undecided_reasons", first.UndecidedReasons);
            _ = insert.Parameters.AddWithValue("category_digests", DBNull.Value);
            _ = insert.Parameters.AddWithValue("declared_changes", DBNull.Value);
            _ = insert.Parameters.AddWithValue("document", DBNull.Value);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync(token));
        }

        var recording = new TaxonomyVersions(world.DataSource).RecordAsync([second], token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: recording);
        await writing.CommitAsync(token);
        return await recording;
    }

    private static async Task<(string, string, string, string, string)> ReadAsync(ContentWorld world, string statement)
    {
        var parts = ((string)(await world.InDomainAsync(1, statement))!).Split('|');
        return (parts[0], parts[1], parts[2], parts[3], parts[4]);
    }
}
