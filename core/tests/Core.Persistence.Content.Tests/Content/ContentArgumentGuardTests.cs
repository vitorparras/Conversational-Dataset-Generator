using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Campaigning;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What is missing or out of its bound on the way into the annotations, the assignments, the drafts and the versions of the taxonomy is refused by name, before any connection opens.</summary>
public sealed class ContentArgumentGuardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ConstructorsRefuseWhatIsMissingByName()
    {
        using var dataSource = Unreachable();

        Assert.Equal(
            ["dataSource", "time", "comparison", "dataSource", "dataSource", "time", "drawing", "dataSource", "time", "drawing", "dataSource", "dataSource", "time", "dataSource", "time", "measuring", "telling", "dataSource", "dataSource"],
            [
                Assert.Throws<ArgumentNullException>(() => new Annotations(null!, TimeProvider.System, SeededAnnotations.Alike)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Annotations(dataSource, null!, SeededAnnotations.Alike)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Annotations(dataSource, TimeProvider.System, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Assignments(null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Campaigns(null!, TimeProvider.System, CampaignCase.Drawing)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Campaigns(dataSource, null!, CampaignCase.Drawing)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Campaigns(dataSource, TimeProvider.System, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CampaignAssignments(null!, TimeProvider.System, CampaignCase.Drawing)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CampaignAssignments(dataSource, null!, CampaignCase.Drawing)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CampaignAssignments(dataSource, TimeProvider.System, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CampaignPairings(null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Divergences(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Divergences(dataSource, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Measurements(null!, TimeProvider.System, Nothing, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Measurements(dataSource, null!, Nothing, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Measurements(dataSource, TimeProvider.System, null!, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new Measurements(dataSource, TimeProvider.System, Nothing, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new WorkList(null!, TimeSpan.FromDays(1))).ParamName,
                Assert.Throws<ArgumentNullException>(() => new AnnotationDrafts(null!, TimeSpan.FromDays(1))).ParamName,
            ]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PersonThatIsNotOfTheRegistryIsNoActor(long person) =>
        Assert.Equal("personId", Assert.Throws<ArgumentOutOfRangeException>(() => ContentActor.Person(person)).ParamName);

    [Fact]
    public void LifetimeOfADraftThatIsNotPositiveIsRefused()
    {
        using var dataSource = Unreachable();

        Assert.Equal(
            ["lifetime", "lifetime"],
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkList(dataSource, TimeSpan.Zero)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => new AnnotationDrafts(dataSource, TimeSpan.Zero)).ParamName,
            ]);
    }

    [Fact]
    public async Task WhatIsAskedOrWrittenIsRefusedByNameWhenItIsMissing()
    {
        using var dataSource = Unreachable();
        var annotations = new Annotations(dataSource, TimeProvider.System, SeededAnnotations.Alike);
        var assignments = new Assignments(dataSource);
        var versions = new TaxonomyVersions(dataSource);

        Assert.Equal(
            ["items", "row", "items", "request", "draft", "rows", "defectsOf", "version"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => annotations.ClearancesOfAsync(1, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => annotations.RecordAsync(null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.AreReachedAsync(1, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => new WorkList(dataSource, TimeSpan.FromDays(1)).PageAsync(1, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => new AnnotationDrafts(dataSource, TimeSpan.FromDays(1)).KeepAsync(1, 1, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => versions.RecordAsync(null!, (_, _) => [], Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => versions.RecordAsync([], null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => versions.LoadedAtAsync(ContentActor.Person(1), 1, null!, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task CampaignIsAskedOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        var campaigns = new Campaigns(dataSource, TimeProvider.System, CampaignCase.Drawing);
        var (act, declared, setting) = (new CampaignAct(1, 1), new CampaignDeclaration(), new CampaignSetting(TaxonomyVersion: null, Suggests: false));

        Assert.Equal(
            ["act", "act", "act", "declared", "setting", "act", "declared", "ground"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.GroundAsync(null!, null, setting, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.CurrentAsync(null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.OpenAsync(null!, declared, setting, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.OpenAsync(act, null!, setting, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.OpenAsync(act, declared, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => campaigns.CloseAsync(null!, 1, Token))).ParamName,
                Assert.Throws<ArgumentNullException>(() => CampaignRule.DefectsOf(null!, new CampaignGround(setting, [], 0, AnotherOpen: false))).ParamName,
                Assert.Throws<ArgumentNullException>(() => CampaignRule.DefectsOf(declared, null!)).ParamName,
            ]);
    }

    [Fact]
    public async Task AssignmentOfACampaignIsAskedOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        var assignments = new CampaignAssignments(dataSource, TimeProvider.System, CampaignCase.Drawing);

        Assert.Equal(
            ["act", "division", "act", "asked", "act", "label"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.RedistributeAsync(null!, 1, string.Empty, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.RedistributeAsync(new CampaignAct(1, 1), 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.LookUpAsync(null!, new LabelAsked(1, "AAA-AAA", Seen: 0), Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.LookUpAsync(new CampaignAct(1, 1), null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.LookupsAsync(null!, 1, "AAA-AAA", Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => assignments.LookupsAsync(new CampaignAct(1, 1), 1, null!, Token))).ParamName,
            ]);
    }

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
            ["dataSource", "verifier", "time", "act", "selection", "digests", "versions", "versions", "stoppedAt"],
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
            ]);
    }

    [Fact]
    public void DraftWrittenAsTextShowsNeitherTheRecipientNorTheContract() =>
        Assert.Equal(
            $"ExportRequestDraft {{ Campaign = 7, Digest = {SeededExportRequests.Digest} }}", SeededExportRequests.Draft(7, recipient: "zqx-quem-recebe", contract: "zqx-referencia").ToString());

    [Fact]
    public async Task OpinionIsGivenOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        var opinions = new ReadinessOpinions(dataSource, TimeProvider.System, NothingJudged, Nothing, NothingTold);

        Assert.Equal(
            ["dataSource", "time", "judging", "measuring", "telling", "act", "act"],
            [
                Assert.Throws<ArgumentNullException>(() => new ReadinessOpinions(null!, TimeProvider.System, NothingJudged, Nothing, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ReadinessOpinions(dataSource, null!, NothingJudged, Nothing, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ReadinessOpinions(dataSource, TimeProvider.System, null!, Nothing, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ReadinessOpinions(dataSource, TimeProvider.System, NothingJudged, null!, NothingTold)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ReadinessOpinions(dataSource, TimeProvider.System, NothingJudged, Nothing, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => opinions.IssueAsync(null!, 1, 1, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => opinions.LatestAsync(null!, Token))).ParamName,
            ]);
        Assert.Equal("limit", (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => opinions.IssueAsync(new CampaignAct(1, 1), 1, 0, Token))).ParamName);
    }

    [Fact]
    public async Task RequestsToExportAreListedOnlyToSomeoneAndFromTheFirstPage()
    {
        using var dataSource = Unreachable();

        Assert.Equal("act", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportListing.RequestsAsync(dataSource, null!, 1, Token))).ParamName);
        Assert.Equal("page", (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ExportListing.RequestsAsync(dataSource, new CampaignAct(1, 1), 0, Token))).ParamName);
        Assert.Equal("act", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportListing.ToDecideAsync(dataSource, null!, Token))).ParamName);
    }

    [Fact]
    public async Task CheckOfARequestIsWrittenOnlyWithHowItEnded()
    {
        using var dataSource = Unreachable();

        Assert.Equal("check", (await Assert.ThrowsAsync<ArgumentNullException>(() => ExportChecks.CloseAsync(dataSource, 1, 1, null!, Token))).ParamName);
    }

    [Fact]
    public async Task CampaignIsMeasuredOnlyWithEverythingItNeeds()
    {
        using var dataSource = Unreachable();
        var measurements = new Measurements(dataSource, TimeProvider.System, Nothing, NothingTold);
        var kept = new MeasurementBase
        {
            DomainId = 1,
            CampaignId = 1,
            TaxonomyVersion = "zqx",
            Unit = "zqx",
            EveryReplicated = false,
            Credit = "zqx",
            Distance = "zqx",
            Suggestion = false,
            DecimalPlaces = 6,
        };

        Assert.Equal(
            ["act", "request", "act", "first", "second"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => measurements.MeasureAsync(null!, new MeasurementRequest([1], EveryReplicated: false, 1), Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => measurements.MeasureAsync(new CampaignAct(1, 1), null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => measurements.OfCampaignAsync(null!, 1, Token))).ParamName,
                Assert.Throws<ArgumentNullException>(() => MeasurementComparison.PreventedBy(null!, kept)).ParamName,
                Assert.Throws<ArgumentNullException>(() => MeasurementComparison.PreventedBy(kept, null!)).ParamName,
            ]);
        Assert.Equal(
            "request.Limit",
            (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => measurements.MeasureAsync(new CampaignAct(1, 1), new MeasurementRequest([1], EveryReplicated: false, 0), Token))).ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task PageOfTheWorkListThatTakesNothingOrMoreThanTheMostIsRefused(int take)
    {
        using var dataSource = Unreachable();

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new WorkList(dataSource, TimeSpan.FromDays(1)).PageAsync(1, 1, new WorkRequest(Drafted: null, 1, take), Token));

        Assert.Equal(("request.Take", take), (refused.ParamName, refused.ActualValue));
    }

    [Fact]
    public async Task PageOfTheDivergencesThatIsMissingOrTakesNothingIsRefused()
    {
        using var dataSource = Unreachable();
        var divergences = new Divergences(dataSource, TimeProvider.System);

        Assert.Equal(
            ["asked", "asked.Take"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => divergences.QueueAsync(1, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => divergences.QueueAsync(1, 1, new DivergenceRequest(1, 0), Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task RecordingNoVersionOfTheTaxonomyFindsNoDefectAndOpensNoConnection()
    {
        using var dataSource = Unreachable();

        Assert.Null(await new TaxonomyVersions(dataSource).RecordAsync([], (_, _) => ["zqx-defect"], Token));
    }

    [Fact]
    public void SpansOfTheSupportThatAreMissingAreRefused() =>
        Assert.Equal("spans", Assert.Throws<ArgumentNullException>(() => AnnotationSupport.LinesOf(null!)).ParamName);

    [Fact]
    public void WorkThatTheDatabaseDoesNotKnowIsRefusedWithTheReason()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => ContentActor.Of((SystemWork)99));

        Assert.StartsWith("The work is not one the database knows.", refused.Message, StringComparison.Ordinal);
    }

    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");

    private static string NothingJudged(CampaignStanding standing) => throw new NotSupportedException("Nothing is judged here.");

    private static IReadOnlyList<CampaignScreen> NothingTold(IReadOnlyList<Measurement> kept, IReadOnlyList<KeptOpinion> given, ToldCampaign now, int limit) => throw new NotSupportedException("Nothing is told here.");

    private static MeasuredCampaign Nothing(CampaignReadings campaign) => throw new NotSupportedException("Nothing is measured here.");
}
