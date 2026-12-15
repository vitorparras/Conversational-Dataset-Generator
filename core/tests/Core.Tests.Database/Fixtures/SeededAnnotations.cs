using Core.Persistence.Content;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The annotations behind the tests of their reach: a version of the taxonomy for the domain and an annotation of an item, written by the pieces of production, as the author would.
/// </summary>
internal static class SeededAnnotations
{
    /// <summary>The name of the version every annotation of these worlds labels with.</summary>
    public const string Version = "ensaio-1";

    /// <summary>Records the version of the taxonomy in the domain, which an annotation needs before it is written.</summary>
    public static async Task VersionAsync(NpgsqlDataSource app, int domainId)
    {
        var refused = await new TaxonomyVersions(app).RecordAsync(
            [new TaxonomyVersionRow(domainId, Version, new string('a', 64), "zqx-cat-a\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente\nfora-da-taxonomia")],
            TestContext.Current.CancellationToken);
        Assert.Null(refused);
    }

    /// <summary>Records, as its author, the annotation of the item with the category given, and answers its identifier.</summary>
    public static async Task<long> RecordAsync(NpgsqlDataSource app, int domainId, long author, long item, string category = "zqx-cat-a")
    {
        var result = await TryRecordAsync(app, Row(domainId, author, item, category));
        Assert.Equal(AnnotationOutcome.Recorded, result.Outcome);
        return result.Id!.Value;
    }

    /// <summary>An annotation of the item with the category given, to be given another target before it is written.</summary>
    public static AnnotationRow Row(int domainId, long author, long? item, string category = "zqx-cat-a") =>
        new(domainId, author, Version, item)
        {
            Categories = category,
            Principal = category,
            PrincipalDerived = false,
            AxisValues = "zqx-eixo/alto",
            Scope = ScopeOf(item),
        };

    /// <summary>The scope of who opened the item alone, a block of its own; of the whole material, with one item read, when no item is given.</summary>
    public static AnnotationScope ScopeOf(long? item) => new(item, item, item is null ? null : false, ItemsRead: 1);

    /// <summary>Records the annotation given, as production does, and answers what became of it.</summary>
    public static Task<AnnotationResult> TryRecordAsync(NpgsqlDataSource app, AnnotationRow row) =>
        new Annotations(app, TimeProvider.System).RecordAsync(row, TestContext.Current.CancellationToken);
}
