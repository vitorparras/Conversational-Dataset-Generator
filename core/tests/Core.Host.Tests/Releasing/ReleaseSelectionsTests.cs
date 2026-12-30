using Core.Export;
using Core.Host.Campaigning;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Dating;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests.Releasing;

/// <summary>The gathering as the host mounts it: with the shift of the domain drawn or not, what refuses the set is told, and nothing comes with it.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseSelectionsTests
{
    private const string Label = "deslocamento-datas/1/v1";

    private static readonly ExportRequest Request = new("restrita", LeavesOut: false);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignWithoutAnOpinionIsRefusedWhetherOrNotTheShiftIsDrawn()
    {
        await using var database = await WithACampaignAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var ask = await AskAsync(source);

        var undrawn = await GatherAsync(source, ask);
        _ = await new DateShifts(source, SubmissionWorld.SealingOf([Label])).EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        var drawn = await GatherAsync(source, ask);

        Assert.All([undrawn, drawn], gathering => Assert.Contains(gathering.Refusals, refusal => refusal.Kind == ExportRefusalKind.WithoutOpinion));
        Assert.Equal((true, false), (IsNotDrawn(undrawn), IsNotDrawn(drawn)));
        Assert.Equal((null, null), (undrawn.Content, drawn.Content));

        static bool IsNotDrawn(ReleaseGathering gathering) => gathering.Refusals.Any(refusal => refusal.Kind == ExportRefusalKind.ShiftNotDrawn);
    }

    [DatabaseFact]
    public async Task StepWithoutACaseIsNamedByTheRefusal()
    {
        await using var database = await WithACampaignAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var steps = new SanitizationSteps([.. CompositionRoot.StepsOf().Steps, new ConversationRerun.ForgetStep("zqx_sem_caso", [])]);

        var gathering = await GatherAsync(source, await AskAsync(source), steps);

        Assert.Equal(["zqx_sem_caso"], Assert.Single(gathering.Refusals, refusal => refusal.Kind == ExportRefusalKind.StepWithoutACase).Names);
    }

    private static async Task<ReleaseAsk> AskAsync(NpgsqlDataSource source)
    {
        var campaign = Assert.IsType<Campaign>(await new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing).LatestAsync(1, Token)).Id;
        return new ReleaseAsk(1, campaign, Request, new ExportSelection { Version = "ensaio-1" });
    }

    private static Task<ReleaseGathering> GatherAsync(NpgsqlDataSource source, ReleaseAsk ask, SanitizationSteps? steps = null) => new ReleaseSelections(
        source,
        new DomainShifts(source, new LabelledKeySource(Label)),
        new ReleaseTerms([Request.Condition], _ => new ExportFloors(1, 0, 100), "zqx-base", "9.9.9", "zqx-selo"),
        steps ?? CompositionRoot.StepsOf()).GatherAsync(ask, Token);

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
