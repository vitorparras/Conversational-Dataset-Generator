using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the entries of the glossary, and the load of the restore puts them back with the moment each one had, the one replaced still named by the one that replaced it.</summary>
[Trait("Category", "Database")]
public sealed class RestoredGlossaryTests
{
    private const string Rows =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', id, term, meaning, usage_context, example, common_meaning, distinction, dek_wrapped, written_by, written_at, replaces), ',' ORDER BY id) FROM content.glossary_entry";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheEntriesWithTheirMoments()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: WrittenAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.glossary_entry.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.NotNull(source);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Two entries, the second in the place of the first, by the one who curates and whose grant ends before the copy.
    private static async Task WrittenAsync(FidelityWorld world)
    {
        await world.MakeCuratorAsync();
        foreach (var replaced in new long?[] { null, 1 })
        {
            var draft = new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo") { CommonMeaning = "zqx-comum", Distinction = "zqx-distincao", Replaces = replaced };
            Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, 1, draft, TestContext.Current.CancellationToken)).Outcome);
        }

        await world.RunAsOwnerAsync("UPDATE public.domain_grant SET revoked_at = now() WHERE revoked_at IS NULL");
    }
}
