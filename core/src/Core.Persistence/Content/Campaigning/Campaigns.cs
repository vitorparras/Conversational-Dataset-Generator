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
    private readonly NpgsqlDataSource dataSource;
    private readonly CampaignDrawing drawing;
    private readonly CampaignWriting writing;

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
        writing = new CampaignWriting(dataSource, time);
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
            return await new CampaignOpening(transaction.AsCustodyScope(), drawing, act, setting).GroundAsync(declared, cancellationToken).ConfigureAwait(false);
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
    public async Task<CampaignResult> OpenAsync(CampaignAct act, CampaignDeclaration declared, CampaignSetting setting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(setting);
        IReadOnlyList<CampaignDefect> defects = [];
        CustodyResult? refused = null;
        try
        {
            return await writing.RunAsync(
                act,
                async scope =>
                {
                    var opening = new CampaignOpening(scope, drawing, act, setting);
                    var ground = await opening.GroundAsync(declared, cancellationToken).ConfigureAwait(false);
                    defects = CampaignRule.DefectsOf(declared, ground);
                    if (defects.Count > 0)
                    {
                        return null;
                    }

                    (var campaign, refused) = await opening.WriteAsync(declared, ground, cancellationToken).ConfigureAwait(false);
                    return refused is null ? CustodyEvent.CampaignOpened(act.PersonId, campaign) : null;
                },
                () => defects.Count > 0 ? new CampaignResult(CampaignOutcome.Defective) { Defects = defects } : new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = refused },
                cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (ChangedMeanwhile(failed.ConstraintName) is { } changed)
        {
            return changed;
        }
    }

    /// <summary>Closes the campaign, for good, whether or not what was declared to end it has happened.</summary>
    /// <param name="act">Who closes it, and where.</param>
    /// <param name="campaign">The campaign, which must be the one open in the domain.</param>
    /// <param name="cancellationToken">Cancels the closing.</param>
    public Task<CampaignResult> CloseAsync(CampaignAct act, long campaign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        Bound closing = new("campaign", NpgsqlDbType.Bigint, campaign);
        return writing.RunAsync(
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

    // What was true when the domain was read and no longer is when the campaign is written, by the guard of the database that refused it.
    private static CampaignResult? ChangedMeanwhile(string? constraint) => constraint switch
    {
        "campaign_opened_by_the_curation" => new CampaignResult(CampaignOutcome.NotCuration),
        "campaign_person_annotates" or "assignment_to_who_annotates" => new CampaignResult(CampaignOutcome.Defective) { Defects = [CampaignDefect.PersonNotAnnotating] },
        "campaign_of_version" => new CampaignResult(CampaignOutcome.Defective) { Defects = [CampaignDefect.TaxonomyChanged] },
        "campaign_item_of_item" or "assignment_of_accepted_item" => new CampaignResult(CampaignOutcome.Defective) { Defects = [CampaignDefect.ItemsChanged] },
        _ => null,
    };

    private static async Task<CampaignProgress> ProgressAsync(CustodyScope scope, Bound campaign, CancellationToken cancellationToken) =>
        (await RowsAsync(
            scope,
            ContentQueries.ReadCampaignProgress,
            [campaign, Annotation],
            row => new CampaignProgress(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2)) { Lacking = row.GetInt32(3) },
            cancellationToken).ConfigureAwait(false)).SingleOrDefault() ?? new CampaignProgress(0, 0);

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
            Items = row.GetInt32(17),
        };
    }

    private static CampaignPerson PersonOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetString(1));

    private static Bound Annotation => new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation);
}
