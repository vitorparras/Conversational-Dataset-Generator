using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The register reads back what the submission brought, field by field, and the batch a repeated file points to:
/// the digest the origin informed when there is one, and the previous batch only for the one rejected as already received.
/// </summary>
[Trait("Category", "Database")]
public sealed class BatchReceiptReadingTests
{
    private const string Hex40 = "0123456789abcdef0123456789abcdef01234567";

    [DatabaseFact]
    public async Task ReceiptIsReadWithEachFieldAndTheDeclaredDigestOnlyWhenOneWasInformed()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var declared = new SubmissionReceipt(new string('a', 32), 1234, new string('a', 64), "name_with_path") { Declared = new DeclaredDigest("sha1", Hex40) };
        var plain = new SubmissionReceipt(new string('b', 32), 56, new string('b', 64));

        var withDigest = (await ReadAsync(world, await OpenAsync(world, declared)))!.Receipt!;
        var withoutDigest = (await ReadAsync(world, await OpenAsync(world, plain)))!.Receipt!;

        Assert.Equal(
            (new string('a', 32), 1234L, new string('a', 64), "name_with_path", new DeclaredDigest("sha1", Hex40)),
            (withDigest.Submission, withDigest.Bytes, withDigest.Digest, withDigest.Warning, withDigest.Declared));
        Assert.Equal(
            (new string('b', 32), 56L, new string('b', 64), (string?)null, (DeclaredDigest?)null),
            (withoutDigest.Submission, withoutDigest.Bytes, withoutDigest.Digest, withoutDigest.Warning, withoutDigest.Declared));
    }

    [DatabaseFact]
    public async Task OnlyTheBatchRejectedAsAlreadyReceivedPointsToTheAcceptedOneOfTheSameFile()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var accepted = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, 'c');
        var acceptance = await IngestionWorld.AcceptAsync(world, accepted);
        var repeated = await OpenAsync(world, new SubmissionReceipt(new string('d', 32), 10, new string('c', 64)));
        var repeatRejection = await IngestionWorld.RejectAsync(world, repeated, BatchMotives.AlreadyReceived);
        var otherMotive = await OpenAsync(world, new SubmissionReceipt(new string('e', 32), 10, new string('c', 64)));
        var otherRejection = await IngestionWorld.RejectAsync(world, otherMotive, "too_large");
        var open = await OpenAsync(world, new SubmissionReceipt(new string('f', 32), 10, new string('c', 64)));
        Assert.Equal(
            (BatchOutcome.Accepted, BatchOutcome.Rejected, BatchOutcome.Rejected),
            (acceptance.Outcome, repeatRejection.Outcome, otherRejection.Outcome));

        var previous = new List<long?>();
        foreach (var batch in new[] { repeated, accepted, otherMotive, open })
        {
            previous.Add((await ReadAsync(world, batch))!.PreviousBatch);
        }

        Assert.Equal<long?>([accepted, null, null, null], previous);
    }

    private static async Task<long> OpenAsync(BatchesWorld world, SubmissionReceipt receipt)
    {
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(
            new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)),
            TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Opened, opened.Outcome);
        return opened.BatchId!.Value;
    }

    private static Task<BatchEntry?> ReadAsync(BatchesWorld world, long batch) =>
        new BatchRegister(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [IngestionWorld.Domain], batch, TestContext.Current.CancellationToken);
}
