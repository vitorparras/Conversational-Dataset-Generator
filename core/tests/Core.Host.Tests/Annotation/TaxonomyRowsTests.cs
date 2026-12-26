using System.Text.Json;
using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// What the host makes of the taxonomies the start loaded from the synthetic files: the row each version is kept by, with the parent of every subcategory and the values of every
/// axis, and the list of the domains, each with the version of its taxonomy and of its dimensions, which share the file.
/// </summary>
public sealed class TaxonomyRowsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RowKeepsEveryCategoryWithItsParentEveryAxisValueEveryReasonAndTheFile()
    {
        var kept = await LoadedAsync();

        var row = CodebookParts.RowOf(kept.Of(1)!);

        Assert.Equal(
            new TaxonomyVersionRow(1, "zqx-domain-a", "ensaio-1", kept.Of(1)!.Digest, "zqx-cat-a\nzqx-cat-a/zqx-cat-a1\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente\nfora-da-taxonomia", TaxonomyComparison.DigestsOf(kept.Of(1)!.Taxonomy), Document: await File.ReadAllTextAsync(Path.Combine(TaxonomyFiles.Folder, "zqx-domain-a.json"), Token)),
            row);
    }

    /// <summary>The route of the taxonomy answers what is in force without the examples withheld, and the file has them all.</summary>
    [Fact]
    public async Task FileGoesToTheRowAndNotToWhatTheRouteAnswers()
    {
        var loaded = (await LoadedAsync()).Of(1)!;

        var answered = JsonSerializer.SerializeToNode(loaded, JsonSerializerOptions.Web)!.AsObject();

        Assert.NotEmpty(loaded.Document);
        Assert.Equal(["domain", "file", "digest", "taxonomy"], answered.Select(property => property.Key));
    }

    [Fact]
    public async Task RowKeepsEachDeclaredChangeByItsKindAndItsCategory()
    {
        var loaded = (await LoadedAsync()).Of(1)!;
        TaxonomyChange[] changes =
            [new("zqx-um", TaxonomyChangeKind.Clarified), new("zqx-dois", TaxonomyChangeKind.Redefined), new("zqx-tres", TaxonomyChangeKind.Removed), new("zqx-quatro", TaxonomyChangeKind.Split)];

        var row = CodebookParts.RowOf(loaded with { Taxonomy = loaded.Taxonomy with { Changes = changes } });

        Assert.Equal("clarified/zqx-um\nredefined/zqx-dois\nremoved/zqx-tres\nsplit/zqx-quatro", row.DeclaredChanges);
        Assert.Null(CodebookParts.RowOf(loaded with { Taxonomy = loaded.Taxonomy with { Changes = [] } }).DeclaredChanges);
    }

    [Fact]
    public async Task RowOfADomainWithNoAxisHasNoValues()
    {
        var kept = await LoadedAsync();

        var row = CodebookParts.RowOf(kept.Of(2)!);

        Assert.Equal((null, "zqx-cat-c", "contexto-insuficiente"), (row.AxisValues, row.Categories, row.UndecidedReasons));
    }

    [Fact]
    public async Task DatabaseThatFailsToKeepTheVersionsRefusesTheStartAndNoTaxonomyIsInForce()
    {
        var kept = new TaxonomiesInForce();
        await using var unreachable = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);

        var check = await CheckOf(kept, CodebookParts.RecorderOf(unreachable, new ReversalScreensWorld.MapKeySource())).RunAsync(Token);

        Assert.Equal((CheckStatus.Failed, "nenhum domínio sobe: o banco não gravou as versões da taxonomia; confira o banco e inicie de novo"), (check.Status, check.Message));
        Assert.Null(kept.Of(1));
    }

    [Fact]
    public async Task ListedDomainCarriesTheVersionOfItsTaxonomyAndOfItsDimensionsAndADomainNotLoadedNone()
    {
        var kept = await LoadedAsync();
        var created = DateTimeOffset.UnixEpoch;
        ListedDomain[] listed = [new(1, "zqx-domain-a", created, null, null), new(3, "zqx-domain-c", created, null, null)];

        Assert.Equal(
            [new(1, "zqx-domain-a", created, "ensaio-1", "ensaio-1"), new(3, "zqx-domain-c", created, null, null)],
            CodebookParts.Versioned(listed, kept));
        Assert.Equal(listed, CodebookParts.Versioned(listed, kept: null));
    }

    /// <summary>The check of the start over the two synthetic domains, with the writing of the versions given.</summary>
    private static TaxonomyCheck CheckOf(TaxonomiesInForce kept, Func<IReadOnlyList<TaxonomyInForce>, CancellationToken, Task<string?>> record) =>
        new(_ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(1, "zqx-domain-a"), new(2, "zqx-domain-b")]), TaxonomyFiles.Folder, record, kept);

    /// <summary>The two synthetic domains as the check of the start loads them.</summary>
    private static async Task<TaxonomiesInForce> LoadedAsync()
    {
        var kept = new TaxonomiesInForce();
        var check = await CheckOf(kept, (_, _) => Task.FromResult<string?>(null)).RunAsync(Token);
        Assert.Equal(CheckStatus.Passed, check.Status);
        return kept;
    }
}
