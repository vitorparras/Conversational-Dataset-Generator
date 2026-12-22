using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the examples withheld, and the load of the restore puts them back as the copy has them, after the version of the taxonomy they are of.</summary>
[Trait("Category", "Database")]
public sealed class RestoredExampleWithheldTests
{
    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheExampleWithheld()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: WithheldAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        const string Rows = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.example_withheld t";
        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows));
        _ = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.example_withheld.jsonl"), TestContext.Current.CancellationToken));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    private static async Task WithheldAsync(FidelityWorld world)
    {
        using var custody = SyntheticCustody.Holding("texto-bruto/1/v1");
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await new ExampleWithholding(world.DataSource, custody.Content).WithholdAsync(
            1, new TaxonomyExamples(SeededAnnotations.Version, [new CategoryExample("zqx-cat-a", "exemplo zqx")]), ["um exemplo zqx inteiro"], TestContext.Current.CancellationToken);
    }
}
