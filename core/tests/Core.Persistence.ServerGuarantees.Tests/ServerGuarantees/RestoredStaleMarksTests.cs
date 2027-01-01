using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The mark of the annotation whose text changed, and the spans of its support, go with the copy and come back with the restore as they were, on that annotation alone and with its moment.</summary>
[Trait("Category", "Database")]
public sealed class RestoredStaleMarksTests
{
    private const string Marks =
        "SELECT string_agg(concat_ws(':', a.id, a.item_id, coalesce((SELECT s.marked_at::text FROM content.annotation_stale s WHERE s.annotation_id = a.id), 'em dia')), ',' ORDER BY a.id) "
        + "FROM content.annotation a WHERE a.target_kind = 'span'";

    private const string Readings = "SELECT string_agg(concat_ws(':', id, item_id, coalesce(stale_at::text, 'em dia')), ',' ORDER BY id) FROM content.span_reading";

    private const string Supports =
        "SELECT string_agg(concat_ws(':', annotation_id, item_id, span_start, span_end, coalesce(stale_at::text, 'em dia')), ',' ORDER BY id) FROM content.annotation_support";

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
        var readings = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Readings);
        Assert.NotNull(readings);
        Assert.Equal([false, true], readings.Split(',').Select(reading => reading.EndsWith(":em dia", StringComparison.Ordinal)));
        Assert.Equal(readings, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Readings));
    }

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheSupport()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: OneOfTwoChangedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Supports);
        Assert.NotNull(source);
        Assert.Equal([false, true], source.Split(',').Select(support => support.EndsWith(":em dia", StringComparison.Ordinal)));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Supports));
    }

    // A span of each of two items, and each item with a support, the first of which is emptied after.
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
        var annotations = new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike);
        foreach (var item in items)
        {
            var support = AnnotationSupport.LinesOf([new AnnotationSupport(item, 1, 0, 5, Assert.NotNull(await annotations.ClearanceOfAsync(author, 1, item, Token)))]);
            var supported = await SeededAnnotations.TryRecordAsync(world.DataSource, SeededAnnotations.Row(1, author, item) with { Support = support });
            Assert.Equal(AnnotationOutcome.Recorded, supported.Outcome);
            _ = await SeededAnnotations.RecordSpanAsync(world.DataSource, 1, author, item, (0, 5));
        }

        await world.MakeCuratorAsync();
        var emptying = new ItemEmptying(ContentActor.Person(author), 1, items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);
    }
}
