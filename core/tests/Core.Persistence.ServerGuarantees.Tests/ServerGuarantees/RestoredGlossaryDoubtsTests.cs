using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the doubts about a term, and the load of the restore puts them back as they were: one answered, one open and one whose term went with the text.</summary>
[Trait("Category", "Database")]
public sealed class RestoredGlossaryDoubtsTests
{
    private const string Rows =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', id, item_id, coalesce(term::text, '-'), coalesce(dek_epoch, 0), coalesce(dek_wrapped::text, '-'), raised_by, raised_at, "
        + "coalesce(answered_by, 0)), ',' ORDER BY id) FROM content.glossary_doubt";

    private const string States =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', term IS NOT NULL, answered_by IS NOT NULL), ',' ORDER BY id) FROM content.glossary_doubt";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheDoubtsAsTheyWere()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: RaisedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        Assert.NotNull(source);
        Assert.Equal("f:f,t:t,t:f", (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, States));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Three doubts of the one who annotates and then curates: the item of the first is emptied, the second is answered and the third stays open.
    private static async Task RaisedAsync(FidelityWorld world)
    {
        var items = new List<long>();
        foreach (var text in new[] { "um", "dois", "tres" })
        {
            items.Add(await world.Writer.AddPseudonymizedItemAsync(
                1, ItemTexts.PseudonymizedItem($"texto bruto {text} zqx", $"texto sanitizado {text} zqx", $"texto pseudonimizado {text} zqx"), Token));
        }

        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        await world.AssignAsync(1);
        var annotations = new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike);
        foreach (var item in items)
        {
            var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(1, 1, item, Token));
            Assert.Equal(GlossaryDoubtOutcome.Raised, await world.Doubts.RaiseAsync(1, 1, new(item, clearance, "zqx-termo"), Token));
        }

        await world.MakeCuratorAsync();
        var emptying = new ItemEmptying(ContentActor.Person(1), 1, items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);
        var draft = new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo") { Answers = [2] };
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, 1, draft, Token)).Outcome);
    }
}
