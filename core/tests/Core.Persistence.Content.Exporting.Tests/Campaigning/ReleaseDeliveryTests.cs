using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Core.Export.Writing;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The files of a campaign of the database, handed over: what the chain keeps of the delivery is what whoever has the archive computes from it.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseDeliveryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DeliveredFileMatchesTheDigestOfTheChain()
    {
        await using var ready = await ReleaseCase.CreateAsync();

        var (archive, _, said) = await DeliveredAsync(ready);

        Assert.Equal((Sha256(archive), Sha256(await EntryAsync(archive, DatasetArchive.SumsName))), (said["arquivo"], said["conteudo"]));
        Assert.Contains(said["marca"], Encoding.UTF8.GetString(await EntryAsync(archive, "manifesto.json")), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AlteredManifestIsFoundFromTheDelivery()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var (archive, files, said) = await DeliveredAsync(ready);
        var manifest = Encoding.UTF8.GetString(await EntryAsync(archive, "manifesto.json"));

        var altered = DatasetArchive.Of(new DatasetFile("manifesto.json", Encoding.UTF8.GetBytes(manifest.Replace(said["marca"], "ZXWVTSRQPNML", StringComparison.Ordinal))), files);

        // The digest of the content does not cover the manifest; the one of the archive does.
        Assert.Equal(said["conteudo"], Sha256(await EntryAsync(altered, DatasetArchive.SumsName)));
        Assert.NotEqual(said["arquivo"], Sha256(altered));
    }

    // Asked for, approved, produced and delivered, with the archive that leaves and what the chain says of it.
    private static async Task<(byte[] Archive, IReadOnlyList<DatasetFile> Files, IReadOnlyDictionary<string, string> Said)> DeliveredAsync(MeasurementCase ready)
    {
        var world = ready.World.Content;
        var campaign = await ReleaseCase.ReadyAsync(ready);
        var selection = await ReleaseCase.SelectedAsync(ready, campaign);
        var content = Assert.IsType<DatasetContent>((await ReleaseCase.GatherAsync(ready, campaign, selection)).Content);
        var files = DatasetWriter.Of(content);
        var digest = DatasetArchive.DigestOf(DatasetArchive.SumsOf(files));

        var act = new CampaignAct(1, SeededExportRequests.Curator);
        var draft = SeededExportRequests.Draft(campaign) with { Condition = TestConditions.Strictest, LeavesOut = false, Digest = selection.Digest! };
        Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(act, draft, Token)).Outcome);
        var request = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.export_request"))!;
        await SeededExportRequests.CheckAsync(world, request);
        var second = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(second, request, selection.Digest!, Token)).Outcome);
        var seal = await SeededExportRuns.SealAsync(world, CustodyAuthor.System);
        var run = await SeededExportRuns.SendAsync(world, request);
        var digests = new ExportRunDigests(facts => ReleaseCase.Select(facts).Digest, digest);
        Assert.Equal(ExportRunOutcome.Ready, (await world.ExportRuns.ProduceAsync(1, run, digests, SeededExportRuns.Versions, Token)).Outcome);

        var mark = DeliveryMark.Draw();
        var archive = DatasetArchive.Of(DatasetManifest.Of(content, files, ReleaseCase.Cut, new DatasetDelivery(mark, seal, "aa11")), files);
        var delivery = new ExportDelivery(facts => ReleaseCase.Select(facts) is { Digest: { } set, Condition: { } condition } ? new ExportDeliverySet(set, condition) : null, mark, digest, Sha256(archive));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(act, request, delivery, Token)).Outcome);

        var reference = (string)(await world.ScalarAsync("SELECT reference FROM public.custody_event WHERE step = 'export_delivered'"))!;
        return (archive, files, reference.Split(';').Select(part => part.Split('=')).ToDictionary(part => part[0], part => part[1]));
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static async Task<byte[]> EntryAsync(byte[] archive, string name)
    {
        using var opened = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        await using var content = await Assert.IsType<ZipArchiveEntry>(opened.GetEntry(name)).OpenAsync(Token);
        using var read = new MemoryStream();
        await content.CopyToAsync(read, Token);
        return read.ToArray();
    }
}
