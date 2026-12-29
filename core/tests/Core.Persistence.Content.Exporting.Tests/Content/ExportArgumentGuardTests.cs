using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What is missing or out of its bound on the way into a request to export, its decision, its check, its production and its list is refused by name, before any connection opens.</summary>
public sealed class ExportArgumentGuardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExportIsAskedForOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var requests = new ExportRequests(dataSource, custody.Content, TimeProvider.System);
        var act = new CampaignAct(1, 3);

        Assert.Equal(
            ["dataSource", "protectedContent", "time", "act", "draft"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExportRequests(null!, custody.Content, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRequests(dataSource, null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRequests(dataSource, custody.Content, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => requests.AskAsync(null!, SeededExportRequests.Draft(1), Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => requests.AskAsync(act, null!, Token))).ParamName,
            ]);
        Assert.Equal("draft.Recipient", (await Assert.ThrowsAsync<ArgumentException>(() => requests.AskAsync(act, SeededExportRequests.Draft(1, recipient: " "), Token))).ParamName);
        Assert.Equal("draft.Contract", (await Assert.ThrowsAsync<ArgumentException>(() => requests.AskAsync(act, SeededExportRequests.Draft(1, contract: " "), Token))).ParamName);
    }

    [Fact]
    public async Task ExportIsDecidedAndReadOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var chain = new CustodyChain(dataSource);
        var decisions = new ExportDecisions(dataSource, TimeProvider.System);
        var act = new CampaignAct(1, 3);

        Assert.Equal(
            ["dataSource", "time", "act", "digest", "act", "reason", "dataSource", "protectedContent", "chain", "act"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExportDecisions(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportDecisions(dataSource, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => decisions.ApproveAsync(null!, 1, SeededExportRequests.Digest, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentException>(() => decisions.ApproveAsync(act, 1, " ", Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => decisions.RefuseAsync(null!, 1, ExportRefusalReason.Other, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => decisions.RefuseAsync(act, 1, (ExportRefusalReason)9, Token))).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRequestReader(null!, custody.Content, chain)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRequestReader(dataSource, null!, chain)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRequestReader(dataSource, custody.Content, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => new ExportRequestReader(dataSource, custody.Content, chain).PartiesAsync(null!, 1, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task ProductionIsSentAndClosedOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        var verifier = new CustodyVerifier(dataSource, TimeProvider.System);
        var runs = new ExportRuns(dataSource, verifier, TimeProvider.System);

        Assert.Equal(
            ["dataSource", "verifier", "time", "act", "selection", "digests", "versions", "versions", "stoppedAt", "files", "found", "versions"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExportRuns(null!, verifier, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRuns(dataSource, null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportRuns(dataSource, verifier, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.AskAsync(null!, 1, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentException>(() => runs.CheckAsync(1, 1, " ", Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.ProduceAsync(1, 1, null!, SeededExportRuns.Versions, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.ProduceAsync(1, 1, SeededExportRuns.Digests, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.BlockAsync(1, 1, ExportRunCheck.Seal, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => runs.BlockAsync(1, 1, ExportRunCheck.Chain, SeededExportRuns.Versions, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentException>(() => runs.BlockByResidueAsync(1, 1, " ", [], SeededExportRuns.Versions, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.BlockByResidueAsync(1, 1, SeededExportRequests.Digest, null!, SeededExportRuns.Versions, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => runs.BlockByResidueAsync(1, 1, SeededExportRequests.Digest, [], null!, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task FindingIsReleasedOnlyByWhoIsSaidAndForAReasonOfTheList()
    {
        using var dataSource = Unreachable();
        var releases = new ExportReleases(dataSource, TimeProvider.System);

        Assert.Equal(
            ["dataSource", "time", "act", "act", "reason"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExportReleases(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportReleases(dataSource, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => releases.FindingsAsync(null!, 1, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => releases.ReleaseAsync(null!, 1, 1, ExportReleaseReason.Other, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => releases.ReleaseAsync(new CampaignAct(1, 1), 1, 1, (ExportReleaseReason)99, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task DeliveryNeedsWhoTakesItAndWhatIsHandedOver()
    {
        using var dataSource = Unreachable();
        var verifier = new CustodyVerifier(dataSource, TimeProvider.System);
        var deliveries = new ExportDeliveries(dataSource, verifier, TimeProvider.System);
        var delivery = new ExportDelivery(_ => null, "BCDFGHJKLMNP", SeededExportRuns.Digests.Content, SeededExportRequests.Digest);

        Assert.Equal(
            ["dataSource", "verifier", "time", "act", "delivery"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExportDeliveries(null!, verifier, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportDeliveries(dataSource, null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExportDeliveries(dataSource, verifier, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => deliveries.DeliverAsync(null!, 1, delivery, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => deliveries.DeliverAsync(new CampaignAct(1, 1), 1, null!, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task ProductionStoppedAtACheckThatClosesNoneSaysSo()
    {
        using var dataSource = Unreachable();
        var runs = new ExportRuns(dataSource, new CustodyVerifier(dataSource, TimeProvider.System), TimeProvider.System);

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => runs.BlockAsync(1, 1, ExportRunCheck.Chain, SeededExportRuns.Versions, Token));

        Assert.StartsWith("The check is not one that closes a production.", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DraftWrittenAsTextShowsNeitherTheRecipientNorTheContract() =>
        Assert.Equal(
            $"ExportRequestDraft {{ Campaign = 7, Digest = {SeededExportRequests.Digest} }}", SeededExportRequests.Draft(7, recipient: "zqx-quem-recebe", contract: "zqx-referencia").ToString());

    [Fact]
    public async Task RequestsToExportAreListedOnlyToSomeoneAndFromTheFirstPage()
    {
        using var dataSource = Unreachable();

        Assert.Equal("act", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportListing.RequestsAsync(dataSource, null!, new ExportFilter(), 1, Token))).ParamName);
        Assert.Equal("filter", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportListing.RequestsAsync(dataSource, new CampaignAct(1, 1), null!, 1, Token))).ParamName);
        Assert.Equal("page", (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ExportListing.RequestsAsync(dataSource, new CampaignAct(1, 1), new ExportFilter(), 0, Token))).ParamName);
        Assert.Equal("act", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportListing.ToDecideAsync(dataSource, null!, Token))).ParamName);
    }

    [Fact]
    public async Task CheckOfARequestIsWrittenOnlyWithHowItEnded()
    {
        using var dataSource = Unreachable();

        Assert.Equal("check", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportChecks.CloseAsync(dataSource, 1, 1, null!, Token))).ParamName);
    }

    [Fact]
    public async Task ContentIsGatheredOnlyWithWhoSaysWhatLeaves()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var reader = new ExportContentReader(dataSource, new ProtectedContentReader(dataSource, custody.Content, new CustodyChain(dataSource)));

        Assert.Equal("choosing", (await Assert.ThrowsAsync<ArgumentNullException>(() => reader.GatherAsync(1, 1, null!, Token))).ParamName);
    }

    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
}
