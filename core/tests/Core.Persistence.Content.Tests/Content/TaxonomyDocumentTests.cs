using System.Text;
using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The file of each version of the taxonomy, kept whole beside its digest: written with a new version, given once to one recorded without it, and never another text than the one the digest proves.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyDocumentTests
{
    private const string Kept = "SELECT document FROM content.taxonomy_version WHERE version = 'ensaio-1'";

    /// <summary>With both ends of line, an accent, a quote and an escape: what a text rewritten on the way would lose.</summary>
    private const string Document = "{\r\n  \"version\": \"ensaio-1\",\n\t\"definition\": \"Definição 'sintética' \\u0000 de ensaio ✓\"\n}\n";

    private const string Another = "{ \"version\": \"ensaio-1\", \"definition\": \"Outra definição sintética.\" }";

    private static readonly string Digests = $"zqx-cat-a={new string('1', 64)}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task LoadedVersionKeepsItsDocument()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([Row(Document) with { Document = Document }], Token));

        Assert.Equal(Document, await world.InDomainAsync(1, Kept));
        Assert.Equal(TaxonomyFile.DigestOf(Encoding.UTF8.GetBytes(Document)), await world.InDomainAsync(1, "SELECT digest FROM content.taxonomy_version"));
    }

    /// <summary>A version recorded before the digests of the categories takes both at once; one that has them takes the document alone, and keeps them.</summary>
    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OldVersionReceivesTheDocumentOnce(bool withDigests)
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(Document) with { CategoryDigests = withDigests ? Digests : null }], Token));

        var completed = await versions.RecordAsync([Row(Document) with { CategoryDigests = Digests, Document = Document }], Token);
        var again = await versions.RecordAsync([Row(Document) with { CategoryDigests = Digests, Document = Document }], Token);

        Assert.Equal((null, null), (completed, again));
        Assert.Equal(Document, await world.InDomainAsync(1, Kept));
        Assert.Equal(Digests, await world.InDomainAsync(1, "SELECT category_digests FROM content.taxonomy_version"));
        Assert.Equal(1L, await world.InDomainAsync(1, "SELECT count(*) FROM content.taxonomy_version"));
    }

    /// <summary>Both starts read the version without its document and wait to write it: the second writes nothing over what the first one wrote, which the database would refuse.</summary>
    [DatabaseFact]
    public async Task TwoStartsAtOnceCompleteTheVersionOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(Document)], Token));
        var whole = Row(Document) with { CategoryDigests = Digests, Document = Document };

        var answers = await Contention.WhileHeldAsync(
            world,
            () => Task.WhenAll(versions.RecordAsync([whole], Token), versions.RecordAsync([whole], Token)),
            "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true); SELECT 1 FROM content.taxonomy_version FOR UPDATE",
            "SELECT 1",
            sessions: 2);

        Assert.Equal([null, null], answers);
        Assert.Equal(Document, await world.InDomainAsync(1, Kept));
        Assert.Equal(Digests, await world.InDomainAsync(1, "SELECT category_digests FROM content.taxonomy_version"));
    }

    /// <summary>By the start, whose file is another one, and by the owner, whose text the digest of the row does not prove.</summary>
    [DatabaseFact]
    public async Task DocumentOfAnotherDigestIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row(Document)], Token));

        var ofAnotherFile = await versions.RecordAsync([Row(Another) with { Document = Another }], Token);
        var placed = await RefusedAsync(world, "UPDATE content.taxonomy_version SET document = @document", Another);
        var inserted = await RefusedAsync(
            world,
            "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, undecided_reasons, document) VALUES (1, 'ensaio-2', repeat('a', 64), 'zqx-cat-a', 'zqx-motivo', @document)",
            Another);

        Assert.Contains("a versão 'ensaio-1' já foi carregada com outro conteúdo", ofAnotherFile, StringComparison.Ordinal);
        Assert.Equal((PostgresErrorCodes.CheckViolation, "taxonomy_version_document"), (placed.SqlState, placed.ConstraintName));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "taxonomy_version_document"), (inserted.SqlState, inserted.ConstraintName));
        Assert.Null(await world.InDomainAsync(1, Kept));
    }

    /// <summary>The completion of the document is no way to change another column, and one kept is not replaced nor taken away, by any session.</summary>
    [DatabaseFact]
    public async Task DocumentKeptNeverChanges()
    {
        await using var world = await ContentWorld.CreateAsync();
        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([Row(Document)], Token));

        var withAnotherColumn = await RefusedAsync(world, "UPDATE content.taxonomy_version SET document = @document, version = 'ensaio-2'", Document);
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.taxonomy_version SET document = @document", ("document", Document));
        var replaced = await RefusedAsync(world, "UPDATE content.taxonomy_version SET document = @document", Another);
        var takenAway = await RefusedAsync(world, "UPDATE content.taxonomy_version SET document = nullif(@document, document)", Document);
        var withTheDigests = await RefusedAsync(world, $"UPDATE content.taxonomy_version SET category_digests = '{Digests}', document = nullif(@document, document)", Document);

        Assert.Equal(["CE006", "CE006", "CE006", "CE006"], [withAnotherColumn.SqlState, replaced.SqlState, takenAway.SqlState, withTheDigests.SqlState]);
        Assert.Equal(Document, await world.InDomainAsync(1, Kept));
    }

    /// <summary>A writing, even of no row, is refused while the chain is broken: the version that has its document writes nothing, and the one that lacks it waits for the chain.</summary>
    [DatabaseFact]
    public async Task OnlyTheVersionThatLacksItsDocumentWaitsForTheBrokenChain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        TaxonomyVersionRow complete = Row(Document) with { CategoryDigests = Digests, Document = Document }, lacking = complete with { DomainId = 2, DomainName = "zqx-dominio-2" };
        Assert.Null(await versions.RecordAsync([complete, lacking with { Document = null }], Token));
        await world.BreakTheChainAsync();

        Assert.Null(await versions.RecordAsync([complete], Token));
        Assert.StartsWith("a cadeia de custódia está quebrada", await versions.RecordAsync([lacking], Token), StringComparison.Ordinal);
    }

    /// <summary>The version of the file given, with its digest and without its text.</summary>
    private static TaxonomyVersionRow Row(string file) =>
        new(1, "zqx-dominio-1", "ensaio-1", TaxonomyFile.DigestOf(Encoding.UTF8.GetBytes(file)), "zqx-cat-a", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente");

    private static Task<PostgresException> RefusedAsync(ContentWorld world, string statement, string document) =>
        Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, statement, ("document", document)));
}
