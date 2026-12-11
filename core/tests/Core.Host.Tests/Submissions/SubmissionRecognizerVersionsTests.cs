using Core.Boundary.Http;
using Core.Host.Submissions;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Versions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The versions of the model and of the contract of the recognizer kept with the batch (issue 1117): the ones the language service declares when the batch opens for the analysis,
/// none when the batch is turned back as it opens, when the service gives none, or when the one it gives is longer than the batch keeps.
/// </summary>
public sealed class SubmissionRecognizerVersionsTests
{
    private const string Versions = "SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.ingestion_batch ORDER BY id";

    private static readonly ServiceVersions Declared = new(VersionValue.Present("2"), VersionValue.Present("zqx-service-1"), VersionValue.Present("zqx-model-7"));

    [DatabaseFact]
    public async Task BatchOpenedForTheAnalysisKeepsTheVersionsTheServiceDeclared()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var kept = await Declaring(world, Declared).SubmitAsync(SubmissionWorld.Request(), TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Accepted, "zqx-model-7|2"), (kept.State, (await world.StoredAsync(Versions)).Single()));
    }

    [DatabaseFact]
    public async Task BatchTurnedBackAsItOpensKeepsNoVersion()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var turned = await Declaring(world, Declared).SubmitAsync(SubmissionWorld.Request("a,b\n"), TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Rejected, "-|-"), (turned.State, (await world.StoredAsync(Versions)).Single()));
    }

    [DatabaseFact]
    public async Task ServiceThatDeclaresNoVersionLeavesTheBatchWithNone()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var kept = await Declaring(world, ServiceVersions.Absent).SubmitAsync(SubmissionWorld.Request(), TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Accepted, "-|-"), (kept.State, (await world.StoredAsync(Versions)).Single()));
    }

    [DatabaseFact]
    public async Task VersionPastWhatTheBatchKeepsIsLeftOutAndTheSubmissionStillKept()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var versions = Declared with { Model = VersionValue.Present(new string('m', 129)) };

        var kept = await Declaring(world, versions).SubmitAsync(SubmissionWorld.Request(), TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Accepted, "-|2"), (kept.State, (await world.StoredAsync(Versions)).Single()));
    }

    /// <summary>The service of the submissions over the world, with a language service that declares the versions given.</summary>
    private static SubmissionService Declaring(SubmissionWorld world, ServiceVersions versions)
    {
        var conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);
        var intake = SubmissionWorld.Intake(1_000_000, conditions, world.Content, world.DataSource) with { Versions = new Reader(versions) };
        return new SubmissionService(intake, world.Batches, world.DataSource, NullLogger.Instance);
    }

    private sealed class Reader(ServiceVersions answer) : IServiceVersionReader
    {
        public Task<ServiceVersions> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(answer);
    }
}
