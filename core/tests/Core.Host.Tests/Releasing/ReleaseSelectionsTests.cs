using Core.Export;
using Core.Host.Campaigning;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Dating;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests.Releasing;

/// <summary>The gathering as the host mounts it: the key of the installation opens the shift of the domain, and what refuses the set is told without a text being read.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseSelectionsTests
{
    private const string Label = "deslocamento-datas/1/v1";

    private static readonly ExportRequest Request = new("restrita", LeavesOut: false);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task GatheringTellsWhatRefusesTheSetByTheKeyOfTheInstallation()
    {
        await using var database = await WithACampaignAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var campaign = Assert.IsType<Campaign>(await new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing).LatestAsync(1, Token)).Id;
        var ask = new ReleaseAsk(1, campaign, Request, new ExportSelection { Version = "ensaio-1" });

        var undrawn = await GatherAsync(source, ask);
        _ = await new DateShifts(source, SubmissionWorld.SealingOf([Label])).EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        var drawn = await GatherAsync(source, ask);

        Assert.Contains(ExportRefusalKind.ShiftNotDrawn, undrawn.Refusals.Select(refusal => refusal.Kind));
        Assert.DoesNotContain(ExportRefusalKind.ShiftNotDrawn, drawn.Refusals.Select(refusal => refusal.Kind));
        Assert.Contains(ExportRefusalKind.WithoutOpinion, drawn.Refusals.Select(refusal => refusal.Kind));
        Assert.Equal((null, null), (undrawn.Content, drawn.Content));
    }

    private static Task<ReleaseGathering> GatherAsync(NpgsqlDataSource source, ReleaseAsk ask) => new ReleaseSelections(
        source,
        new DomainShifts(source, new LabelledKeySource(Label)),
        new ReleaseTerms([Request.Condition], _ => new ExportFloors(1, 0, 100), "zqx-base", "9.9.9")).GatherAsync(ask, Token);

    private static async Task<ScratchDatabase> WithACampaignAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-dominio-1')",
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-seed', 'Anotação')",
            $"INSERT INTO public.derivation_label (label) VALUES ('{Label}')");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await SeededAnnotations.VersionAsync(source, 1);
        await SeededCampaigns.CoverAsync(database.AppConnectionString, 1);
        return database;
    }
}
