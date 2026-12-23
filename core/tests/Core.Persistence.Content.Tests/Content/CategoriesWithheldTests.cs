using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The categories whose examples are withheld are read by the version that declares them.</summary>
[Trait("Category", "Database")]
public sealed class CategoriesWithheldTests
{
    private const long Curator = 3;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CategoryIsWithheldInItsVersionAndInNoOther()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var examples = new TaxonomyExamples(SeededAnnotations.Version, [new CategoryExample("zqx-cat-a", "exemplo zqx da categoria"), new CategoryExample("zqx-cat-b", "exemplo zqx ausente")]);
        await new ExampleWithholding(world.DataSource, world.Content).WithholdAsync(1, examples, ["um exemplo zqx da categoria inteiro"], Token);
        var versions = new TaxonomyVersions(world.DataSource);

        Assert.Equal(["zqx-cat-a"], await versions.WithheldAsync(ContentActor.Person(Curator), 1, SeededAnnotations.Version, Token));
        Assert.Empty(await versions.WithheldAsync(ContentActor.Person(Curator), 1, "zqx-outra", Token));
    }

    [DatabaseFact]
    public async Task VersionMissingIsRefusedByName()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(() => new TaxonomyVersions(world.DataSource).WithheldAsync(world.Actor, 1, null!, Token));

        Assert.Equal("version", refused.ParamName);
    }
}
