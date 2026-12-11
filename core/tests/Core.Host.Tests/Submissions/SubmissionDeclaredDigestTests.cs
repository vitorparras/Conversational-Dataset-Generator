using Core.Host.Submissions;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The digest the origin informed goes with the submission to the receipt of its batch, with its algorithm (issue 1119), and one out of shape records nothing and reads no byte;
/// the SHA-256 the submission computed stays the digest of the receipt.
/// </summary>
public sealed class SubmissionDeclaredDigestTests
{
    private const string Sha1 = "0123456789abcdef0123456789abcdef01234567";

    [DatabaseFact]
    public async Task DigestTheOriginInformedIsKeptWithItsAlgorithmBesideTheSha256OfTheSubmission()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var outcome = await world.SubmitAsync(SubmissionWorld.Request() with { DigestAlgorithm = "sha1", DeclaredDigest = Sha1.ToUpperInvariant() });
        var entry = await world.Service.DetailAsync([SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);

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
}
