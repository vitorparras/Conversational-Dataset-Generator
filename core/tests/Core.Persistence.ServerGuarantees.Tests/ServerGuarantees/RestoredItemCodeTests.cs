using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>An item keeps its code through the copy and the restore: the load never draws another.</summary>
[Trait("Category", "Database")]
public sealed class RestoredItemCodeTests
{
    [DatabaseFact]
    public async Task RestoredCopyHasTheSameCodes()
    {
        const string Codes = "SELECT string_agg(t.id || '=' || t.code || '=' || l.code, ',' ORDER BY t.id) FROM content.item_text t JOIN content.item_listing l ON l.item_id = t.id";
        await using var copied = await CopiedWorld.CreateAsync();

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Codes));
        Assert.All(source.Split(','), line => Assert.Matches("^[0-9]+=([A-HJ-NP-Z2-9]{16})=\\1$", line));
        Assert.Equal(source, await FidelityWorld.InSystemScopeAsync(restored.App, 1, Codes));
    }
}
