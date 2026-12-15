using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The mark of the annotation whose text changed goes with the copy and comes back with the restore as it was, on that annotation alone and with its moment.</summary>
[Trait("Category", "Database")]
public sealed class RestoredStaleMarksTests
{
    private const string Marks =
        "SELECT string_agg(concat_ws(':', a.id, a.item_id, coalesce((SELECT s.marked_at::text FROM content.annotation_stale s WHERE s.annotation_id = a.id), 'em dia')), ',' ORDER BY a.id) "
        + "FROM content.annotation a";

    private const string Person = "SELECT id FROM public.person WHERE name = 'zqx-active'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheMarkOfTheTextChanged()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: OneOfTwoChangedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Marks);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.annotation_stale.jsonl"), Token);
        Assert.NotNull(source);
        Assert.Equal([false, true], source.Split(',').Select(annotation => annotation.EndsWith(":em dia", StringComparison.Ordinal)));
        _ = Assert.Single(lines);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Marks));
    }

    // A span of each of two items, the first of which is emptied after.
    private static async Task OneOfTwoChangedAsync(FidelityWorld world)
    {
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var author = (long)(await world.InDomainAsync(1, Person))!;
        var items = new List<long>();
        foreach (var number in new[] { "um", "dois" })
        {
            var item = await world.Writer.AddPseudonymizedItemAsync(
                1, ItemTexts.PseudonymizedItem($"texto bruto {number} zqx", $"texto sanitizado {number} zqx", $"texto pseudonimizado {number} zqx"), Token);
            items.Add(item);
        }

        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        await world.AssignAsync(1);
        var annotations = new Annotations(world.DataSource, TimeProvider.System);
        foreach (var item in items)
        {
            var span = new AnnotationSpan(0, 5, Assert.NotNull(await annotations.ClearanceOfAsync(author, 1, item, Token)));
            var recorded = await SeededAnnotations.TryRecordAsync(world.DataSource, SeededAnnotations.Row(1, author, item) with { Span = span });
            Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        }

        await world.MakeCuratorAsync();
        var emptying = new ItemEmptying(ContentActor.Person(author), 1, items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);
    }
}
