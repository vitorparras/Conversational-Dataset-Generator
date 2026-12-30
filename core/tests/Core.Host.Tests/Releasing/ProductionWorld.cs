using System.Globalization;
using System.Net;
using Core.Boundary.Http;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Logging;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>A request approved by a second person who curates, sent to be produced by who asked for it, and what makes its production, with a destination of the seal that is invented.</summary>
internal sealed class ProductionWorld : IAsyncDisposable
{
    private static readonly Guid Installation = new("11111111-1111-4111-8111-111111111111");

    private const string States =
        "SELECT coalesce(string_agg(state || coalesce(':' || stopped_at, '') || CASE WHEN content_digest IS NULL THEN '' ELSE ':made' END, ',' ORDER BY id), 'none') FROM content.export_run";

    private readonly LoggerFactory loggers;
    private readonly List<SealSendingService> sendings = [];

    private ProductionWorld() => loggers = new LoggerFactory([Log]);

    internal required ReleaseWorld Release { get; init; }

    internal long Request { get; private set; }

    internal ExportRuns Runs => new(Release.Inner.Submissions.DataSource, new CustodyVerifier(Release.Inner.Submissions.DataSource, TimeProvider.System), TimeProvider.System);

    internal RecordedLog Log { get; } = new();

    /// <summary>The seals that reached the invented destination.</summary>
    internal List<string> Sent { get; } = [];

    /// <summary>What the invented destination answers.</summary>
    internal SealDeliveryResult Answer { get; set; } = SealDeliveryResult.Arrived;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Starts with a request approved, and nothing sent yet.</summary>
    /// <param name="first">What the first item says.</param>
    internal static async Task<ProductionWorld> ApprovedAsync(string first = "zqx um")
    {
        var world = new ProductionWorld { Release = await ReleaseWorld.StartAsync(first) };
        try
        {
            world.Request = await AskedAsync(world.Release);
            ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world.Release, ApproveOf(world.Request), world.Release.Inner.Second));
            return world;
        }
        catch
        {
            await world.DisposeAsync();
            throw;
        }
    }

    /// <summary>Starts with the export already sent to be produced.</summary>
    /// <param name="first">What the first item says.</param>
    internal static async Task<ProductionWorld> SentAsync(string first = "zqx um")
    {
        var world = await ApprovedAsync(first);
        _ = await world.SendAgainAsync();
        return world;
    }

    /// <summary>Starts with the export already produced.</summary>
    internal static async Task<ProductionWorld> MadeAsync()
    {
        var world = await SentAsync();
        Assert.True(await world.MakeAsync());
        return world;
    }

    /// <summary>Asks for the same set again, has it approved and produced, and goes on with that request.</summary>
    internal async Task MakeAnotherAsync()
    {
        Request = await AskedAsync(Release);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(Release, ApproveOf(Request), Release.Inner.Second));
        _ = await SendAgainAsync();
        Assert.True(await MakeAsync());
    }

    /// <summary>What hands the exports over, with another way to draw the marks.</summary>
    internal ReleaseHandover HandoverDrawing(Func<string> draw)
    {
        var source = Release.Inner.Submissions.DataSource;
        var deliveries = new ExportDeliveries(source, new CustodyVerifier(source, TimeProvider.System), TimeProvider.System);
        return new ReleaseHandover(Release.Selections, Runs, deliveries, new ChainSealer(source, TimeProvider.System)) { Draw = draw };
    }

    /// <summary>Sends the export to be produced, and answers the production.</summary>
    internal async Task<long> SendAgainAsync()
    {
        var asked = await Runs.AskAsync(new CampaignAct(SubmissionWorld.Domain, Release.Inner.Curator), Request, Token);
        Assert.Equal(ExportRunAskOutcome.Asked, asked.Outcome);
        return asked.Run!.Value;
    }

    /// <summary>What makes the productions, as another process would have it.</summary>
    /// <param name="isManual">Whether a person keeps the seal, and none is sent.</param>
    /// <param name="progress">What is told of it.</param>
    internal ReleaseProduction Production(bool isManual = false, ReleaseProgress? progress = null)
    {
        var sending = new SealSendingService(isManual ? null : Steps(), TimeProvider.System, loggers);
        sendings.Add(sending);
        return new(Release.Inner.Submissions.DataSource, Runs, Release.Selections, sending, progress ?? new ReleaseProgress(), loggers);
    }

    /// <summary>Makes the oldest production once, and says whether it ended.</summary>
    internal Task<bool?> MakeAsync(bool isManual = false, ReleaseProgress? progress = null) => Production(isManual, progress).StepAsync(SubmissionWorld.Domain, Token);

    /// <summary>Has who approved the request release every finding it is stopped by.</summary>
    internal async Task ReleaseEveryFindingAsync()
    {
        var releases = new ExportReleases(Release.Inner.Submissions.DataSource, TimeProvider.System);
        var found = await Release.Inner.ScalarAsync("SELECT string_agg(id::text, ',' ORDER BY id) FROM content.export_finding WHERE released_at IS NULL");
        foreach (var finding in found.Split(',').Select(id => long.Parse(id, CultureInfo.InvariantCulture)))
        {
            var act = new CampaignAct(SubmissionWorld.Domain, Release.Inner.Second);
            Assert.Equal(CampaignOutcome.Done, (await releases.ReleaseAsync(act, Request, finding, ExportReleaseReason.InventedExample, Token)).Outcome);
        }
    }

    /// <summary>What is told of the last production of the request.</summary>
    internal async Task<ReleaseProgressNote?> NoteAsync(ReleaseProgress progress) =>
        progress.Of(Request, long.Parse(await Release.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_run"), CultureInfo.InvariantCulture));

    /// <summary>The state of each production, the check that stopped it and whether it was made.</summary>
    internal Task<string> StatesAsync() => Release.Inner.ScalarAsync(States);

    /// <summary>Seals the chain as it stands, by the author given.</summary>
    internal async Task SealAsync(CustodyAuthor author)
    {
        var sealer = Sealer();
        Assert.Equal(CustodyOutcome.Appended, (await sealer.RecordAsync(await sealer.MakeAsync(Token), author, Token)).Recorded.Outcome);
    }

    /// <summary>Has something happen once, just before the key is read while the production is at the check given.</summary>
    internal void WhenAt(ExportRunCheck check, ReleaseProgress progress, long run, Func<Task> act)
    {
        Release.Key.BeforeNextReading = LookAsync;

        Task LookAsync()
        {
            if (progress.Of(Request, run)?.At == check)
            {
                return act();
            }

            Release.Key.BeforeNextReading = LookAsync;
            return Task.CompletedTask;
        }
    }

    /// <summary>Has the database refuse, with the state given, every event of the step given.</summary>
    internal Task FailAtAsync(string step, string sqlState) => Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.a_zqx_fails() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '{sqlState}'; END $f$; "
        + $"CREATE TRIGGER a_zqx_fails BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = '{step}') EXECUTE FUNCTION public.a_zqx_fails()");

    public async ValueTask DisposeAsync()
    {
        sendings.ForEach(sending => sending.Dispose());
        loggers.Dispose();
        Log.Dispose();
        await Release.DisposeAsync();
    }

    private ChainSealer Sealer() =>
        new(Release.Inner.Submissions.DataSource, TimeProvider.System) { Identity = new SealIdentity(Installation, Release.Key, CompositionRoot.DerivationOf) };

    private SealSteps Steps()
    {
        var sealer = Sealer();
        return new SealSteps(sealer.MakeAsync, SendAsync, (seal, token) => sealer.RecordAsync(seal, CustodyAuthor.System, token), _ => Task.FromResult<DateTimeOffset?>(null));

        Task<SealDeliveryResult> SendAsync(string text, CancellationToken cancellationToken)
        {
            Sent.Add(text);
            return Task.FromResult(Answer);
        }
    }
}
