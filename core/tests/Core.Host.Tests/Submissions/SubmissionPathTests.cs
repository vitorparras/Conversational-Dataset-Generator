using System.Net;
using System.Security.Cryptography;
using System.Text;
using Core.Boundary.Contracts;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Ingestion;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The path of a file from the door to the items (issue 79, part 1): what was read and conferred is kept as one item per unit with its raw text sealed and the batch accepted;
/// what was turned back leaves the batch rejected with the reason and no item; and when the key that seals is not there, or the writing fails, the path says so by a code
/// and keeps nothing of the material, registering the submission as rejected with the motive and no item (CA-4).
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionPathTests
{
    private const string Declared = "zqx_sigilosa,zqx_media,zqx_livre";

    private static readonly Dictionary<string, string> Values = new()
    {
        ["Ingestion:Conditions"] = Declared,
        ["Ingestion:MaxBytes"] = "1000000",
        ["Replication:MinLength"] = "20",
        ["Replication:MinSenders"] = "2",
    };

    [DatabaseFact]
    public async Task FileConferredIsKeptAsOneItemPerUnitAndTheBatchStaysOpenForTheReview()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var outcome = await world.SubmitAsync(SubmissionWorld.Request());
        var entry = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Accepted, BatchState.Open, 2L), (outcome.State, entry!.State, await world.ItemRowsAsync()));
    }

    [DatabaseFact]
    public async Task FormThatTheMaterialDoesNotHaveLeavesTheBatchRejectedWithTheReasonAndNoItem()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var request = SubmissionWorld.Request() with { DeclaredForm = MaterialForm.Comment };

        var outcome = await world.SubmitAsync(request);
        var entry = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Rejected, BatchState.Rejected, outcome.Reason!.Code, 0L), (outcome.State, entry!.State, entry.Reason, await world.ItemRowsAsync()));
    }

    [DatabaseFact]
    public async Task FileThatTheReaderCannotReadLeavesTheBatchRejectedWithTheReasonAndNoItem()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(content: "isto nao e um arquivo de conversa"));
        var entry = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Rejected, BatchState.Rejected, outcome.Reason!.Code, 0L), (outcome.State, entry!.State, entry.Reason, await world.ItemRowsAsync()));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DomainThatHasNoKeyToSealWithKeepsNothingNotTheBatchNorTheItemWhateverTheOrigin(bool originUnknown)
    {
        await using var world = await SubmissionWorld.CreateAsync(labels: ["texto-bruto/2/v1"]);
        var request = SubmissionWorld.Request() with { OriginUnknown = originUnknown, Origin = originUnknown ? null : SubmissionWorld.Origin };

        var outcome = await world.SubmitAsync(request);

        Assert.Equal((SubmissionKind.NotRecorded, BatchOutcome.DomainUnknown, 0L, 0L), (outcome.Kind, outcome.Failure, await world.BatchCountAsync(), await world.ItemRowsAsync()));
    }

    [DatabaseFact]
    public async Task WritingThatFailsAfterTheBatchOpenedRejectsItWithNoItemAndSaysSoByACode()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var conditions = OriginConditions.Of([SubmissionWorld.Strictest]);
        await using var broken = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d;Timeout=2");
        var intake = SubmissionWorld.Intake(1_000_000, conditions, world.Content, broken);
        var service = new SubmissionService(intake, new IngestionBatches(world.DataSource, conditions), world.DataSource, NullLogger.Instance);

        var outcome = await service.SubmitAsync(SubmissionWorld.Request(), TestContext.Current.CancellationToken);
        var entry = await service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

        Assert.Equal(
            (SubmissionKind.Unavailable, "write_failed", BatchState.Rejected, "write_failed", 0L),
            (outcome.Kind, outcome.Code, entry!.State, entry.Reason, await world.ItemRowsAsync()));
    }

    [DatabaseTheory]
    [InlineData(MasterKeyFailureKind.Absent)]
    [InlineData(MasterKeyFailureKind.Unreadable)]
    [InlineData(MasterKeyFailureKind.WrongSize)]
    public async Task KeyThatSealsTheContentNotThereMakesTheScreenSay503AndRegistersTheSubmissionRejectedWithNoItemAndNoMaterial(MasterKeyFailureKind kind)
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync(replaced: (services, source) => NoKey(services, source, kind));
        var fields = SubmissionScreensRouteTests.Fields(origin: null);
        fields["originUnknown"] = "true";
        var bytes = Encoding.UTF8.GetBytes(SubmissionWorld.Conversation);

        var (status, _, page) = await world.PostAsync(fields);
        var entry = Assert.Single(await world.BatchesAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Contains(SubmissionTexts.NotKept, page, StringComparison.Ordinal);
        Assert.Equal(
            (BatchState.Rejected, "content_key_unavailable", SubmissionWorld.Person, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))),
            (entry.State, entry.Reason, entry.SubmittedBy, entry.Receipt!.Bytes, entry.Receipt.Digest));
        Assert.Equal((1L, 0L, 0L), (await world.Inner.BatchCountAsync(), await world.Inner.ItemRowsAsync(), await world.Inner.OriginRowsAsync()));
        Assert.DoesNotContain("ZQXPRIMEIRO", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OriginDeclaredWithNoKeyToSealItStaysDeclaredAndItsTextIsKeptNowhere()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync(replaced: (services, source) => NoKey(services, source, MasterKeyFailureKind.Absent));

        var (status, _, _) = await world.PostAsync(SubmissionScreensRouteTests.Fields());
        var entry = Assert.Single(await world.BatchesAsync());

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "declared", 0L), (status, entry.OriginState, await world.Inner.OriginRowsAsync()));
        Assert.DoesNotContain(SubmissionWorld.Origin, await world.Inner.Database.DumpAsync(), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task KeyThatCannotBeReadStillOffersTheFormOfTheSubmission()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync(replaced: (services, source) => NoKey(services, source, MasterKeyFailureKind.Absent));

        var page = await world.PageAsync(ScreenPaths.BatchNew);

        Assert.Contains("type=\"file\"", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task KeyThatCannotBeReadLeavesTheListAndTheDetailOfTheBatchesAnswered()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync(replaced: (services, source) => NoKey(services, source, MasterKeyFailureKind.Absent));
        var batch = (await world.Inner.SubmitAsync(SubmissionWorld.Request())).Batch!.Value;

        var listed = await world.PageAsync(ScreenPaths.Batches);
        var detail = await world.PageAsync(ScreenPaths.BatchOf(batch));

        Assert.Contains(ScreenPaths.BatchOf(batch), listed, StringComparison.Ordinal);
        Assert.Contains(BatchTexts.StateOf(BatchState.Open), detail, StringComparison.Ordinal);
    }

    /// <summary>The service as the host composes it, over a key that cannot be read for the reason given.</summary>
    private static void NoKey(IServiceCollection services, NpgsqlDataSource source, MasterKeyFailureKind kind) =>
        _ = services.AddSingleton(_ => new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(new FailingKeySource(kind)).BuildServiceProvider())
            .AddSingleton<IRecognizer>(AnsweringRecognizer.Finding())
            .AddSingleton(provider => SubmissionParts.BatchesOf(provider, Values))
            .AddSingleton<RunningSubmissions>()
            .AddSingleton(provider => SubmissionParts.ServicesOf(provider, Values));
}
