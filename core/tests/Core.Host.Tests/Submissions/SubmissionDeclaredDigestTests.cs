using System.Net;
using Core.Host.Endpoints;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The digest the origin informed goes with the submission to the receipt of its batch, with its algorithm (issue 1119), and one out of shape records nothing and reads no byte;
/// the SHA-256 the submission computed stays the digest of the receipt and the one that recognizes a repeat (issue #1205).
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionDeclaredDigestTests
{
    private const string Sha1 = "0123456789abcdef0123456789abcdef01234567";

    [DatabaseFact]
    public async Task DigestTheOriginInformedIsKeptWithItsAlgorithmBesideTheSha256OfTheSubmission()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var outcome = await world.SubmitAsync(SubmissionWorld.Request() with { DigestAlgorithm = "sha1", DeclaredDigest = Sha1.ToUpperInvariant() });
        var entry = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

        Assert.Equal((new DeclaredDigest("sha1", Sha1), outcome.Sha256), (entry!.Receipt!.Declared, entry.Receipt.Digest));
    }

    [DatabaseFact]
    public async Task DigestOutOfTheShapeOfItsAlgorithmRecordsNothingAndReadsNoByteAndTheFieldIsNamed()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var request = SubmissionWorld.Request() with { DigestAlgorithm = "md5", DeclaredDigest = Sha1 };

        var outcome = await world.SubmitAsync(request);

        Assert.Equal(
            (SubmissionKind.Invalid, "declared_digest:invalid", 0L, 0L),
            (outcome.Kind, string.Join(',', outcome.Fields!.Select(field => $"{field.Field}:{field.Code}")), request.Content.Position, await world.BatchCountAsync()));
    }

    [DatabaseFact]
    public async Task TheFormOfTheScreenCarriesTheAlgorithmAndTheDigestToTheReceipt()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync();
        var fields = SubmissionScreensRouteTests.Fields();
        fields["digestAlgorithm"] = "sha1";
        fields["declaredDigest"] = Sha1;

        _ = await world.PostAsync(fields);
        var listed = await world.PageAsync(ScreenPaths.Batches);

        Assert.Equal(new DeclaredDigest("sha1", Sha1), Assert.Single(await world.BatchesAsync()).Receipt!.Declared);
        Assert.Contains("(SHA-1)", listed, StringComparison.Ordinal);
        Assert.Contains($"<code>{Sha1}</code>", listed, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TheSameDigestInformedForTwoDifferentFilesIsNoRepeat()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var other = SubmissionWorld.Conversation.Replace("ZQXPRIMEIRO", "ZQXOUTRO", StringComparison.Ordinal);

        var first = await world.SubmitAsync(SubmissionWorld.Request() with { DigestAlgorithm = "sha1", DeclaredDigest = Sha1 });
        await world.AcceptReviewedAsync(first.Batch!.Value);
        var second = await world.SubmitAsync(SubmissionWorld.Request(content: other) with { DigestAlgorithm = "sha1", DeclaredDigest = Sha1 });

        Assert.Equal((SubmissionState.Accepted, SubmissionState.Accepted, null), (first.State, second.State, second.Reason?.PreviousBatch));
    }

    [DatabaseFact]
    public async Task TheFormRefusedForTheDigestGivesBackTheAlgorithmAndTheDigestTypedAndWritesNothing()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync();
        var fields = SubmissionScreensRouteTests.Fields();
        fields["digestAlgorithm"] = "md5";
        fields["declaredDigest"] = Sha1;

        var (status, _, page) = await world.PostAsync(fields);

        Assert.Equal((HttpStatusCode.BadRequest, 0L), (status, await world.Inner.BatchCountAsync()));
        Assert.Contains("name=\"digestAlgorithm\" value=\"md5\" checked", page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{Sha1}\"", page, StringComparison.Ordinal);
    }
}
