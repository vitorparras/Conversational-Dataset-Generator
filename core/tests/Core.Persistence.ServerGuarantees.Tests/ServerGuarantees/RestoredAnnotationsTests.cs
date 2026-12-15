using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The rule that no annotation reaches another holds a person, never a work of the system: the copy carries the annotations of every author, and the load of the restore puts them back as
/// the copy has them, a second pass still not independent and the first still independent.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredAnnotationsTests
{
    private const string Rows = "SELECT pg_catalog.string_agg(author_id || ':' || not_independent, ',' ORDER BY id) FROM content.annotation";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryAnnotations()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: AnnotatedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.annotation.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(("1:false,3:false,1:true", 3), (source, lines.Length));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Two people annotate one item and the first annotates it again: the person the world adds is the third of the database.
    private static async Task AnnotatedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var item = await world.Writer.AddPseudonymizedItemAsync(
            1, ItemTexts.PseudonymizedItem("texto bruto anotado zqx", "texto sanitizado anotado zqx", "texto pseudonimizado anotado zqx"), TestContext.Current.CancellationToken);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, 1, item);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, 3, item, "zqx-cat-b");
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, 1, item, "zqx-cat-b");
    }
}
