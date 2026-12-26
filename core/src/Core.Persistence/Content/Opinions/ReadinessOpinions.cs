using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Opinions;

/// <summary>
/// The opinions on the set the last campaign of a domain made: gives one from what is recorded, keeps it with the digest of the set, and reads the ones kept. What changes in the set changes the digest,
/// so an opinion left behind is told apart from one that still holds.
/// </summary>
public sealed class ReadinessOpinions
{
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;
    private readonly OpinionJudging judging;
    private readonly CampaignMeasuring measuring;
    private readonly CampaignTelling telling;

    /// <summary>The opinions over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    /// <param name="judging">The rule of the opinion.</param>
    /// <param name="measuring">The arithmetic of the agreement, asked only for the digest of the readings.</param>
    /// <param name="telling">What the agreement and the opinions tell, which the progress and the opinion are weighed with.</param>
    public ReadinessOpinions(NpgsqlDataSource dataSource, TimeProvider time, OpinionJudging judging, CampaignMeasuring measuring, CampaignTelling telling)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(judging);
        ArgumentNullException.ThrowIfNull(measuring);
        ArgumentNullException.ThrowIfNull(telling);
        this.dataSource = dataSource;
        this.judging = judging;
        this.measuring = measuring;
        this.telling = telling;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Gives the opinion on the campaign and keeps it with its event, or says why none was given.</summary>
    /// <param name="act">Who asks, and where; it has to be who evaluates.</param>
    /// <param name="campaign">The campaign, which has to be the last one of the domain.</param>
    /// <param name="limit">The limit of the small slice the domain declares.</param>
    /// <param name="cancellationToken">Cancels the giving.</param>
    public Task<OpinionOutcome> IssueAsync(CampaignAct act, long campaign, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return WithRetryAsync(act, (scope, grant, evaluates) => evaluates ? IssuedAsync(scope, act, grant, campaign, limit, cancellationToken) : Refused(OpinionOutcome.WithoutFunction), cancellationToken);
    }

    /// <summary>The opinions on the last campaign of the domain, read by who evaluates it or curates it; the reading enters the chain with them, or nothing is handed over.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<OpinionReading> LatestAsync(CampaignAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var read = new OpinionReading(OpinionOutcome.Done);
        var outcome = await WithRetryAsync(
            act,
            async (scope, grant, evaluates) =>
            {
                await AsSystemAsync(scope, act, cancellationToken).ConfigureAwait(false);
                if (await LastCampaignAsync(scope, cancellationToken).ConfigureAwait(false) is not { } last)
                {
                    return (OpinionOutcome.NotFound, null);
                }

                var kept = await GivenAsync(scope, last.Id, cancellationToken).ConfigureAwait(false);
                var isCurrent = kept is [.., var newest] && newest.SetDigest == await DigestAsync(scope, last.Id, cancellationToken).ConfigureAwait(false);
                read = read with
                {
                    Campaign = new OpinionCampaign(last.Id, last.Number),
                    Kept = kept,
                    IsCurrent = isCurrent,
                    Items = isCurrent && !evaluates ? await ItemsAsync(scope, last.Id, cancellationToken).ConfigureAwait(false) : [],
                    ByTheEvaluation = evaluates
                };
                await AsPersonAsync(scope, act, cancellationToken).ConfigureAwait(false);
                return (OpinionOutcome.Done, CustodyEvent.MeasurementsRead(act.PersonId, act.DomainId, grant, last.Id));
            },
            cancellationToken).ConfigureAwait(false);
        return outcome is OpinionOutcome.Done ? read : new OpinionReading(outcome);
    }

    /// <summary>The opinions kept of the campaign, the last one last.</summary>
    internal static Task<List<KeptOpinion>> GivenAsync(CustodyScope scope, long campaign, CancellationToken cancellationToken) =>
        RowsAsync(scope, ContentQueries.ReadOpinions, [Of(campaign)], row => new KeptOpinion(row.GetString(0), row.GetString(1), row.GetFieldValue<DateTimeOffset>(2)), cancellationToken);

    private static Bound Of(long campaign) => new("campaign", NpgsqlDbType.Bigint, campaign);

    private static Task<(OpinionOutcome Outcome, CustodyEvent? Recorded)> Refused(OpinionOutcome outcome) => Task.FromResult<(OpinionOutcome, CustodyEvent?)>((outcome, null));

    // The system reads, since an annotation of another and a measurement are hidden from a person, and the person keeps the opinion.
    private static Task AsSystemAsync(CustodyScope scope, CampaignAct act, CancellationToken cancellationToken) =>
        ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), act.DomainId, cancellationToken);

    private static Task AsPersonAsync(CustodyScope scope, CampaignAct act, CancellationToken cancellationToken) =>
        ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken);

    private static async Task<(long Id, int Number, bool Closed, bool EveryoneTwice)?> LastCampaignAsync(CustodyScope scope, CancellationToken cancellationToken) =>
        await RowsAsync(scope, ContentQueries.ReadLatestCampaign, [], row => (row.GetInt64(0), row.GetInt32(1), !row.IsDBNull(14), row.GetInt32(4) == 100), cancellationToken).ConfigureAwait(false) is [var last] ? last : null;

    /// <summary>The digest of the set of the campaign as it is now.</summary>
    internal static async Task<string> DigestAsync(CustodyScope scope, long campaign, CancellationToken cancellationToken) =>
        (string)(await ScalarAsync(scope, (ContentQueries.ReadSetDigest, [Of(campaign)]), cancellationToken).ConfigureAwait(false))!;

    /// <summary>Every item of the campaign with what is recorded of it.</summary>
    internal static Task<List<StandingItem>> ItemsAsync(CustodyScope scope, long campaign, CancellationToken cancellationToken) => RowsAsync(
        scope,
        ContentQueries.ReadCampaignItems,
        [Of(campaign)],
        row => new StandingItem(row.GetInt64(0), row.GetInt32(1), row.GetInt32(2))
        {
            Emptied = row.GetBoolean(3),
            Diverged = row.GetBoolean(4),
            Chosen = row.IsDBNull(5) ? null : row.GetBoolean(5),
            Decided = row.GetBoolean(6),
            Reasons = row.IsDBNull(7) || row.GetString(7) is not { Length: > 0 } reasons ? [] : reasons.Split('\n'),
        },
        cancellationToken);

    private async Task<(OpinionOutcome Outcome, CustodyEvent? Recorded)> IssuedAsync(
        CustodyScope scope, CampaignAct act, long grant, long campaign, int limit, CancellationToken cancellationToken)
    {
        await AsSystemAsync(scope, act, cancellationToken).ConfigureAwait(false);
        if (await LastCampaignAsync(scope, cancellationToken).ConfigureAwait(false) is not { } last || last.Id != campaign)
        {
            return (OpinionOutcome.NotFound, null);
        }

        var given = await GivenAsync(scope, campaign, cancellationToken).ConfigureAwait(false);
        var standing = new CampaignStanding(
            last.Closed,
            await ItemsAsync(scope, campaign, cancellationToken).ConfigureAwait(false),
            await Measurements.IsOfTheReadingsAsync(scope, campaign, measuring, cancellationToken).ConfigureAwait(false))
        {
            Given = given,
            EveryoneTwice = last.EveryoneTwice,
            Limit = limit,
        };
        var digest = await DigestAsync(scope, campaign, cancellationToken).ConfigureAwait(false);

        // What the progress tells is told again first, so that the counts of the two screens are of the same moment whenever it may tell them; it gives way to the opinion, which then hides what is left.
        var told = await new ProgressCounts(dataSource, telling)
            .TellCampaignAsync(scope, act.PersonId, act.DomainId, limit, now => new KeptOpinion(judging(standing with { Told = now }), digest, default), cancellationToken).ConfigureAwait(false);
        await AsSystemAsync(scope, act, cancellationToken).ConfigureAwait(false);
        var kept = await RowsAsync(scope, ContentQueries.ReadMeasurements, [Of(campaign)], Measurements.MeasurementOf, cancellationToken).ConfigureAwait(false);
        var progress = await Measurements.ToldAsync(scope, act.DomainId, campaign, cancellationToken).ConfigureAwait(false);
        var others = progress.Select(at => new CampaignScreen(at)).Concat(telling(kept, given, told!, limit));
        standing = standing with
        {
            Told = told,
            ReadTwice = told!.Shown(CampaignNumbers.Twice, told.Twice),
            Others = [.. others]
        };
        await AsPersonAsync(scope, act, cancellationToken).ConfigureAwait(false);
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId), Of(campaign), new("opinion", NpgsqlDbType.Text, judging(standing)), new("digest", NpgsqlDbType.Text, digest),
            new("person", NpgsqlDbType.Bigint, act.PersonId),
        ];
        var id = (long)(await ScalarAsync(scope, (ContentQueries.InsertOpinion, values), cancellationToken).ConfigureAwait(false))!;
        return (OpinionOutcome.Done, CustodyEvent.OpinionIssued(act.PersonId, id, grant));
    }

    /// <summary>
    /// Runs the step in one transaction with the event it answers, for who evaluates or curates the domain by a grant in force. What is read of the set is recorded in the chain too, so a set that changes
    /// meanwhile refuses the event, and the step starts over.
    /// </summary>
    private async Task<OpinionOutcome> WithRetryAsync(
        CampaignAct act, Func<CustodyScope, long, bool, Task<(OpinionOutcome Outcome, CustodyEvent? Recorded)>> step, CancellationToken cancellationToken)
    {
        var outcome = OpinionOutcome.WithoutFunction;
        var recorded = await ConflictRetry.RunAsync(
            () => AppendedAsync(
                async scope =>
                {
                    await AsPersonAsync(scope, act, cancellationToken).ConfigureAwait(false);
                    var evaluates = await DomainFunction.IsEvaluationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
                    if ((!evaluates && !await DomainFunction.IsCurationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false))
                        || await DomainGrantRegistry.InForceAsync(scope.CreateCommand, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false) is not { } grant)
                    {
                        outcome = OpinionOutcome.WithoutFunction;
                        return null;
                    }

                    (outcome, var answered) = await step(scope, grant, evaluates).ConfigureAwait(false);
                    return answered;
                },
                cancellationToken),
            result => result?.Outcome == CustodyOutcome.Conflict,
            plan,
            cancellationToken).ConfigureAwait(false);
        return recorded is null or { Outcome: CustodyOutcome.Appended } ? outcome : OpinionOutcome.NotRecorded;
    }

    /// <summary>Appends what the act answers in the transaction of the act; a chain already broken is a refusal like the others.</summary>
    private async Task<CustodyResult?> AppendedAsync(Func<CustodyScope, Task<CustodyEvent?>> act, CancellationToken cancellationToken)
    {
        try
        {
            return await CustodyTransaction.AppendAfterAsync(dataSource, act, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return CustodyRefusals.ChainBroken();
        }
    }
}
