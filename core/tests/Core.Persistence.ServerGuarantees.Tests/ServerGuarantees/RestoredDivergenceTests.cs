using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the divergences and their resolutions, and the load of the restore puts them back as the copy has them, after the annotations they are between.</summary>
[Trait("Category", "Database")]
public sealed class RestoredDivergenceTests
{
    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheDivergenceAndItsResolution()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: ResolvedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        foreach (var table in new[] { "divergence", "resolution" })
        {
            var rows = $"SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.{table} t";
            var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, rows));

            _ = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, $"content.{table}.jsonl"), TestContext.Current.CancellationToken));
            Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, rows));
        }
    }

    // Two people read the one item and a third resolves what they diverge in.
    private static async Task ResolvedAsync(FidelityWorld world)
    {
        var token = TestContext.Current.CancellationToken;
        await world.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')", .. SeededGrants.FollowingTheRegistry]);
        var people = await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name IN ('zqx-active', 'zqx-anotadora-b', 'zqx-arbitra') ORDER BY id");
        var (first, second, arbiter) = (Identifier(people[0]), Identifier(people[1]), Identifier(people[2]));
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), token);
        await world.AssignAsync(1);
        var annotations = new Annotations(world.DataSource, TimeProvider.System, (_, _, _, _, _) => ["categories"]);
        foreach (var author in new[] { first, second })
        {
            var row = await SeededAnnotations.InOpenCampaignAsync(world.DataSource, SeededAnnotations.Row(1, author, item));
            Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordAsync(row, token)).Outcome);
        }

        var divergence = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.divergence"));
        var resolution = new DivergenceResolution(1, arbiter, divergence, ResolutionMotive.NeitherFits);
        Assert.Equal(ResolutionOutcome.Resolved, (await new Divergences(world.DataSource, TimeProvider.System).ResolveAsync(resolution, token)).Outcome);
    }

    private static long Identifier(string text) => long.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
