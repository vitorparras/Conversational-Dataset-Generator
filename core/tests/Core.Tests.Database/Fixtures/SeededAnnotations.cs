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
        var row = new AnnotationRow(domainId, author, Version, item) { Categories = category, Principal = category, PrincipalDerived = false, AxisValues = "zqx-eixo/alto" };
        var result = await new Annotations(app, TimeProvider.System).RecordAsync(row, TestContext.Current.CancellationToken);
        Assert.Equal(AnnotationOutcome.Recorded, result.Outcome);
        return result.Id!.Value;
    }
}
