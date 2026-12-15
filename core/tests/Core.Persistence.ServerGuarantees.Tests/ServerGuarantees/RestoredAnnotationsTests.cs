using System.Globalization;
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

    private const string People = "SELECT id::text FROM public.person WHERE name IN ('zqx-anotadora-b', 'zqx-anotadora-c') ORDER BY name";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryAnnotations()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: AnnotatedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.annotation.jsonl"), TestContext.Current.CancellationToken);
        var people = await copied.World.OwnerColumnAsync(People);
        Assert.Equal(($"{people[0]}:false,{people[1]}:false,{people[0]}:true", 3), (source, lines.Length));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Two people of the test annotate one item and the first annotates it again.
    private static async Task AnnotatedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-anotadora-c', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        var people = (await world.OwnerColumnAsync(People)).Select(id => long.Parse(id, CultureInfo.InvariantCulture)).ToList();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var item = await world.Writer.AddPseudonymizedItemAsync(
            1, ItemTexts.PseudonymizedItem("texto bruto anotado zqx", "texto sanitizado anotado zqx", "texto pseudonimizado anotado zqx"), TestContext.Current.CancellationToken);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, people[0], item);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, people[1], item, "zqx-cat-b");
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, people[0], item, "zqx-cat-b");
    }
}
