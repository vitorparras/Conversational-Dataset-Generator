using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Campaigning;

/// <summary>
/// The campaigns of a domain: opens one with everything it declares, its people and its items in one transaction, closes it, and reads what was declared. Nothing here changes a campaign that
/// is open, and the database refuses it too.
/// </summary>
public sealed class Campaigns
{
    private const int Attempts = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;
    private readonly CampaignDrawing drawing;

    /// <summary>The campaigns over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    /// <param name="drawing">The arithmetic of the draw.</param>
    public Campaigns(NpgsqlDataSource dataSource, TimeProvider time, CampaignDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(drawing);
        this.dataSource = dataSource;
        this.drawing = drawing;
        plan = new RetryPlan(Attempts, cancellationToken => Task.Delay(Pause, time, cancellationToken));
    }

    /// <summary>What the domain has now for the campaign declared to open on.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="declared">What is declared, or null before anything is.</param>
    /// <param name="setting">What the running system has in force in the domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<CampaignGround> GroundAsync(CampaignAct act, CampaignDeclaration? declared, CampaignSetting setting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await CampaignOpening.GroundAsync(transaction.AsCustodyScope(), drawing, act, declared, setting, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The campaign open in the domain or, with none open, the last one closed; null when none was ever opened.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<Campaign?> LatestAsync(int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if ((await RowsAsync(scope, ContentQueries.ReadLatestCampaign, [], CampaignOf, cancellationToken).ConfigureAwait(false)).SingleOrDefault() is not { } latest)
            {
                return null;
            }

            Bound campaign = new("campaign", NpgsqlDbType.Bigint, latest.Id);
            var people = await RowsAsync(scope, ContentQueries.ReadCampaignPeople, [campaign], PersonOf, cancellationToken).ConfigureAwait(false);
            return latest with
            {
                People = people,
                Declared = latest.Declared with { People = people.ConvertAll(person => person.Id) },
                Progress = await ProgressAsync(scope, campaign, cancellationToken).ConfigureAwait(false)
            };
        }
    }

    /// <summary>The campaign open in the domain, for who annotates; null with none open.</summary>
    /// <param name="act">Who annotates, and where.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<OpenCampaign?> CurrentAsync(CampaignAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return (await RowsAsync(
                transaction.AsCustodyScope(), ContentQueries.ReadOpenCampaign, [], row => new OpenCampaign(row.GetInt64(0), row.GetBoolean(1)), cancellationToken)
                .ConfigureAwait(false)).SingleOrDefault();
        }
    }

    /// <summary>Opens the campaign declared, with its people, every item of its form and who annotates each, or says everything that keeps it from opening.</summary>
    /// <param name="act">Who opens it, and where.</param>
    /// <param name="declared">What is declared.</param>
    /// <param name="setting">What the running system has in force in the domain.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    public Task<CampaignResult> OpenAsync(CampaignAct act, CampaignDeclaration declared, CampaignSetting setting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(setting);
        IReadOnlyList<CampaignDefect> defects = [];
        CustodyResult? refused = null;
        return WritingAsync(
            act,
            async scope =>
            {
                var ground = await CampaignOpening.GroundAsync(scope, drawing, act, declared, setting, cancellationToken).ConfigureAwait(false);
                defects = CampaignRule.DefectsOf(declared, ground);
                if (defects.Count > 0)
                {
                    return null;
                }

                (var campaign, refused) = await CampaignOpening.WriteAsync(scope, drawing, act, declared, ground, cancellationToken).ConfigureAwait(false);
                return refused is null ? CustodyEvent.CampaignOpened(act.PersonId, campaign) : null;
            },
            () => defects.Count > 0 ? new CampaignResult(CampaignOutcome.Defective) { Defects = defects } : new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = refused },
            cancellationToken);
    }

    /// <summary>Closes the campaign, for good, whether or not what was declared to end it has happened.</summary>
    /// <param name="act">Who closes it, and where.</param>
    /// <param name="campaign">The campaign, which must be the one open in the domain.</param>
    /// <param name="cancellationToken">Cancels the closing.</param>
    public Task<CampaignResult> CloseAsync(CampaignAct act, long campaign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        Bound closing = new("campaign", NpgsqlDbType.Bigint, campaign);
        return WritingAsync(
            act,
            async scope =>
            {
                // The system counts, since an annotation of another is hidden from a person, and the person closes.
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), act.DomainId, cancellationToken).ConfigureAwait(false);
                var progress = await ProgressAsync(scope, closing, cancellationToken).ConfigureAwait(false);
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
                Bound[] values = [closing, new("person", NpgsqlDbType.Bigint, act.PersonId), new("lacking", NpgsqlDbType.Integer, progress.Lacking)];
                return await ScalarAsync(scope, (ContentQueries.CloseCampaign, values), cancellationToken).ConfigureAwait(false) is long
                    ? CustodyEvent.CampaignClosed(act.PersonId, campaign)
                    : null;
            },
            () => new CampaignResult(CampaignOutcome.NotOpen),
            cancellationToken);
    }

    private Task<CampaignResult> WritingAsync(CampaignAct act, Func<CustodyScope, Task<CustodyEvent?>> write, Func<CampaignResult> unwritten, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OnceAsync(act, write, unwritten, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);

    private async Task<CampaignResult> OnceAsync(CampaignAct act, Func<CustodyScope, Task<CustodyEvent?>> write, Func<CampaignResult> unwritten, CancellationToken cancellationToken)
    {
        var curates = false;
        try
        {
            var recorded = await CustodyTransaction.AppendAfterAsync(
                dataSource,
                async scope =>
                {
                    await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
                    curates = await DomainFunction.IsCurationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
                    return curates ? await write(scope).ConfigureAwait(false) : null;
                },
                cancellationToken).ConfigureAwait(false);
            return recorded switch
            {
                null => curates ? unwritten() : new CampaignResult(CampaignOutcome.NotCuration),
                { Outcome: CustodyOutcome.Appended } => new CampaignResult(CampaignOutcome.Done),
                _ => new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = recorded },
            };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException failed) when (failed.ConstraintName == "campaign_open_once")
        {
            return new CampaignResult(CampaignOutcome.Defective) { Defects = [CampaignDefect.AnotherOpen] };
        }
    }

    private static async Task<CampaignProgress> ProgressAsync(CustodyScope scope, Bound campaign, CancellationToken cancellationToken) =>
        (await RowsAsync(scope, ContentQueries.ReadCampaignProgress, [campaign, Annotation], row => new CampaignProgress(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2)), cancellationToken)
            .ConfigureAwait(false)).SingleOrDefault() ?? new CampaignProgress(0, 0);

    private static Campaign CampaignOf(NpgsqlDataReader row)
    {
        DateOnly? until = row.IsDBNull(11) ? null : row.GetFieldValue<DateOnly>(11);
        var declared = new CampaignDeclaration
        {
            Form = row.GetString(3),
            PairPercent = row.GetInt32(4),
            RepeatPercent = row.GetInt32(5),
            RepeatDays = row.GetInt32(6),
            CountsCategories = row.GetBoolean(7),
            CountsPrincipal = row.GetBoolean(8),
            CountsAxes = row.GetBoolean(9),
            Suggestion = row.GetBoolean(10),
            Stop = until is null ? CampaignStop.AllDecided : CampaignStop.OnDate,
            StopOn = until,
            FloorPercent = row.GetInt32(12),
        };
        return new Campaign(row.GetInt64(0), row.GetInt32(1), row.GetString(2), declared)
        {
            OpenedAt = row.GetFieldValue<DateTimeOffset>(13),
            ClosedAt = row.IsDBNull(14) ? null : row.GetFieldValue<DateTimeOffset>(14),
            LackedAtClosing = row.IsDBNull(15) ? null : row.GetInt32(15),
            DivergedAtClosing = !row.IsDBNull(14) && row.GetBoolean(16),
        };
    }

    private static CampaignPerson PersonOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetString(1));

    private static Bound Annotation => new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation);
}
