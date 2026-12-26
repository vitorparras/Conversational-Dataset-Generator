using System.Security.Cryptography;
using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the file of each version of the taxonomy, and the load of the restore puts it back character by character, and leaves without one the version that had none.</summary>
[Trait("Category", "Database")]
public sealed class RestoredTaxonomyDocumentTests
{
    private const string Document = "{\r\n  \"version\": \"ensaio-1\",\n\t\"definition\": \"Definição 'sintética' \\u0000 de ensaio ✓\"\n}\n";

    [DatabaseFact]
    public async Task DocumentSurvivesTheRestore()
    {
        const string kept = "SELECT document FROM content.taxonomy_version WHERE version = 'ensaio-1'";
        const string without = "SELECT count(*) FROM content.taxonomy_version WHERE version = 'ensaio-0' AND document IS NULL";
        await using var copied = await CopiedWorld.CreateAsync(seed: RecordAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        Assert.Equal(Document, await FidelityWorld.InSystemScopeAsync(restored.App, 1, kept));
        Assert.Equal(1L, await FidelityWorld.InSystemScopeAsync(restored.App, 1, without));
    }

    private static async Task RecordAsync(FidelityWorld world)
    {
        var versions = new TaxonomyVersions(world.DataSource);
        var row = new TaxonomyVersionRow(
            1, "zqx-dominio-1", "ensaio-1", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Document))), "zqx-cat-a", null, "contexto-insuficiente", Document: Document);
        Assert.Null(await versions.RecordAsync([row with { Version = "ensaio-0", Digest = new string('0', 64), Document = null }], TestContext.Current.CancellationToken));
        Assert.Null(await versions.RecordAsync([row], TestContext.Current.CancellationToken));
    }
}
