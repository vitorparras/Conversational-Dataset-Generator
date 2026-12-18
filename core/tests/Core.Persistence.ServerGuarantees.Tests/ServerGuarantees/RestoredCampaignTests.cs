using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries a campaign closed and one open, with who annotates in them, their items and their annotations, and the load of the restore puts them back as the copy has them.</summary>
[Trait("Category", "Database")]
public sealed class RestoredCampaignTests
{
    private static readonly string[] Tables = ["campaign", "campaign_person", "campaign_item", "annotation"];

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheCampaign()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: CampaignedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        foreach (var table in Tables)
        {
            var rows = $"SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.{table} t";
            var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, rows);
            var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, $"content.{table}.jsonl"), TestContext.Current.CancellationToken);

            Assert.False(string.IsNullOrEmpty(source));
            Assert.Equal(source.Split('\n').Length, lines.Length);
            Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, rows));
        }

        const string Campaigns = "SELECT string_agg((closed_at IS NOT NULL)::text, ',' ORDER BY id) FROM content.campaign";
        Assert.Equal("true,false", await FidelityWorld.InSystemScopeAsync(restored.App, 1, Campaigns));
    }

    private static async Task CampaignedAsync(FidelityWorld world)
    {
        var token = TestContext.Current.CancellationToken;
        await world.RunAsOwnerAsync([.. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), token);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, 1, item);
        await SeededCampaigns.CloseAsync(world.DataSource.ConnectionString, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
    }
}
