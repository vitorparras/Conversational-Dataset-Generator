using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries what was measured of a campaign, and the load of the restore puts it back as the copy has it, after the campaign it is of.</summary>
[Trait("Category", "Database")]
public sealed class RestoredMeasurementTests
{
    [DatabaseTheory]
    [InlineData(true, 0, 17)]
    [InlineData(false, null, 9)]
    public async Task CopyAndRestoreCarryTheMeasurement(bool opened, int? told, int beside)
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: world => MeasuredAsync(world, opened));

        await using var restored = await RestoredCopy.LoadAsync(copied);

        const string Rows = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.measurement t";
        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows));
        _ = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.measurement.jsonl"), TestContext.Current.CancellationToken));
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
        Assert.Equal(told, (int?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, "SELECT read_twice FROM content.measurement"));
        Assert.Equal(beside, (int?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, "SELECT cardinality(beside) FROM content.measurement"));

        const string Told = "SELECT told::text FROM content.published_count WHERE campaign_id IS NOT NULL";
        var published = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Told);
        Assert.Equal(opened, published is not null);
        Assert.Equal(published, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Told));
    }

    private static async Task MeasuredAsync(FidelityWorld world, bool opened)
    {
        var token = TestContext.Current.CancellationToken;
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-avaliadora', 'Avaliação')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        var evaluator = long.Parse(Assert.Single(await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name = 'zqx-avaliadora'")), System.Globalization.CultureInfo.InvariantCulture);
        var campaign = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.campaign"));

        if (opened)
        {
            Assert.Equal(ProgressOutcome.Read, (await new ProgressCounts(world.DataSource).ReadAsync(evaluator, 1, null, 1, token)).Outcome);
        }

        var measurements = new Measurements(world.DataSource, TimeProvider.System, _ => new MeasuredCampaign("""{"all":[]}""", 6, new string('a', 64), [0]), (_, _, _, _) => []);

        Assert.Equal(MeasurementOutcome.Kept, (await measurements.MeasureAsync(new CampaignAct(1, evaluator), new MeasurementRequest([campaign], EveryReplicated: false, 1), token)).Outcome);
    }
}
