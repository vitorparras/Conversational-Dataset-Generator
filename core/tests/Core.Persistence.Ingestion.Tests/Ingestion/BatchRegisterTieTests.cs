using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>Batches of two domains submitted at the same instant still have one order in the list, the newer first, so that no page repeats or skips one.</summary>
[Trait("Category", "Database")]
public sealed class BatchRegisterTieTests
{
    private const int Other = IngestionWorld.Domain + 1;

    [DatabaseFact]
    public async Task BatchesSubmittedAtTheSameInstantAreListedFromTheNewest()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var older = await OpenInAsync(world, IngestionWorld.Domain, 'a');
        var newer = await OpenInAsync(world, Other, 'b');
        _ = await world.AsSuperuserAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; "
            + "UPDATE content.ingestion_batch SET opened_at = timestamptz '2026-01-02 03:04:05+00'; ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER USER");
        var filter = new BatchFilter { Actor = ContentActor.Of(SystemWork.GuaranteeCheck), Domains = [IngestionWorld.Domain, Other] };

        var listed = await new BatchRegister(world.DataSource).ListAsync(filter, TestContext.Current.CancellationToken);

        Assert.Single(listed.Select(entry => entry.SubmittedAt).Distinct());
        Assert.Equal([newer, older], listed.Select(entry => entry.Id));
    }

    private static async Task<long> OpenInAsync(BatchesWorld world, int domain, char digit)
    {
        var receipt = new SubmissionReceipt(new string(digit, 32), 1, new string(digit, 64));
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(
            new BatchOpening(domain, IngestionWorld.Person, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)), TestContext.Current.CancellationToken);
        return Assert.IsType<long>(opened.BatchId);
    }
}
