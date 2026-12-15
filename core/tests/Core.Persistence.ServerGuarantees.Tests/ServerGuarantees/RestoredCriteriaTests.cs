using Core.Persistence.Content.Criteria;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the decisions of criterion, and the load of the restore puts them back with the moment each one had, the one replaced still named by the one that replaced it.</summary>
[Trait("Category", "Database")]
public sealed class RestoredCriteriaTests
{
    private const string Rows =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', id, question, decision, rationale, dek_wrapped, decided_by, decided_at, replaces), ',' ORDER BY id) FROM content.criterion_decision";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheDecisionsWithTheirMoments()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: DecidedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.criterion_decision.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.NotNull(source);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Two decisions, the second in the place of the first, by the one who curates and whose grant ends before the copy.
    private static async Task DecidedAsync(FidelityWorld world)
    {
        await world.MakeCuratorAsync();
        foreach (var replaced in new long?[] { null, 1 })
        {
            var draft = new CriterionDraft("zqx-pergunta", "zqx-decisao", "zqx-razao", replaced);
            Assert.Equal(CriterionOutcome.Recorded, await world.Criteria.RecordAsync(1, 1, draft, TestContext.Current.CancellationToken));
        }

        await world.RunAsOwnerAsync("UPDATE public.domain_grant SET revoked_at = now() WHERE revoked_at IS NULL");
    }
}
