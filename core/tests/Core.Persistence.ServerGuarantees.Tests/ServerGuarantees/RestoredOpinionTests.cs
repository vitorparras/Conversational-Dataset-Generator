using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the opinion on the set of a campaign, and the load of the restore puts it back as the copy has it, after the campaign it is of.</summary>
[Trait("Category", "Database")]
public sealed class RestoredOpinionTests
{
    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheOpinion()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: IssuedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        const string Rows = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.readiness_opinion t";
        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows));
        _ = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.readiness_opinion.jsonl"), TestContext.Current.CancellationToken));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    private static async Task IssuedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-avaliadora', 'Avaliação')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        var evaluator = long.Parse(Assert.Single(await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name = 'zqx-avaliadora'")), System.Globalization.CultureInfo.InvariantCulture);
        var campaign = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.campaign"));
        var opinions = new ReadinessOpinions(
            world.DataSource, TimeProvider.System, _ => """{"closed":false}""", _ => new MeasuredCampaign("""{"all":[]}""", 6, new string('a', 64), [0]), (_, _, _, _) => null);

        Assert.Equal(OpinionOutcome.Done, await opinions.IssueAsync(new CampaignAct(1, evaluator), campaign, 1, TestContext.Current.CancellationToken));
    }
}
