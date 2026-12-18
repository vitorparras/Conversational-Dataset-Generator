using System.Security.Cryptography;
using Core.Persistence.Content.Assigning;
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
    private const int SeedSize = 32;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The campaigns over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    public Campaigns(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = new RetryPlan(Attempts, cancellationToken => Task.Delay(Pause, time, cancellationToken));
    }

    /// <summary>What the domain has now for a campaign of the form to open on.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="form">The form of the material, or null before it is chosen.</param>
    /// <param name="setting">What the running system has in force in the domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<CampaignGround> GroundAsync(CampaignAct act, string? form, CampaignSetting setting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await GroundInAsync(transaction.AsCustodyScope(), act.DomainId, form, setting, cancellationToken).ConfigureAwait(false);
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

    /// <summary>Whether the campaign open in the domain shows a suggestion to who annotates; null with none open.</summary>
    /// <param name="act">Who annotates, and where.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool?> SuggestsAsync(CampaignAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return (bool?)await ScalarAsync(transaction.AsCustodyScope(), (ContentQueries.ReadCampaignSuggestion, []), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens the campaign declared, with its people and every item of its form, or says everything that keeps it from opening.</summary>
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
        return WritingAsync(
            act,
            async scope =>
            {
                var ground = await GroundInAsync(scope, act.DomainId, declared.Form, setting, cancellationToken).ConfigureAwait(false);
                defects = CampaignRule.DefectsOf(declared, ground);
                return defects.Count > 0 ? null : CustodyEvent.CampaignOpened(act.PersonId, await WrittenAsync(scope, act, declared, setting, cancellationToken).ConfigureAwait(false));
            },
            () => new CampaignResult(CampaignOutcome.Defective) { Defects = defects },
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

    private static async Task<long> WrittenAsync(CustodyScope scope, CampaignAct act, CampaignDeclaration declared, CampaignSetting setting, CancellationToken cancellationToken)
    {
        var campaign = (long)(await ScalarAsync(scope, (ContentQueries.InsertCampaign, Values(act, declared, setting)), cancellationToken).ConfigureAwait(false))!;
        Bound[] of = [DomainOf(act.DomainId), new("campaign", NpgsqlDbType.Bigint, campaign)];
        Bound people = new("people", AssignmentWriting.IdentifierArray, declared.People.Distinct().ToArray());
        _ = await ScalarAsync(scope, (ContentQueries.InsertCampaignPeople, [.. of, people]), cancellationToken).ConfigureAwait(false);
        var taken = await RowsAsync(scope, ContentQueries.ReadItemsToAnnotate, [FormOf(declared.Form)], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
        Bound items = new("items", AssignmentWriting.IdentifierArray, taken.ToArray());
        _ = await ScalarAsync(scope, (ContentQueries.InsertCampaignItems, [.. of, items]), cancellationToken).ConfigureAwait(false);
        return campaign;
    }

    private static async Task<CampaignGround> GroundInAsync(CustodyScope scope, int domainId, string? form, CampaignSetting setting, CancellationToken cancellationToken) => new(
        setting,
        await RowsAsync(scope, ContentQueries.ReadAnnotators, [DomainOf(domainId), Annotation], PersonOf, cancellationToken).ConfigureAwait(false),
        await ScalarAsync(scope, (ContentQueries.ReadItemCountToAnnotate, [FormOf(form)]), cancellationToken).ConfigureAwait(false) is long count ? count : 0,
        await ScalarAsync(scope, (ContentQueries.ReadCampaignIsOpen, []), cancellationToken).ConfigureAwait(false) is true);

    private static async Task<CampaignProgress> ProgressAsync(CustodyScope scope, Bound campaign, CancellationToken cancellationToken) =>
        (await RowsAsync(scope, ContentQueries.ReadCampaignProgress, [campaign, Annotation], row => new CampaignProgress(row.GetInt32(0), row.GetInt32(1)), cancellationToken)
            .ConfigureAwait(false)).SingleOrDefault() ?? new CampaignProgress(0, 0);

    private static Bound[] Values(CampaignAct act, CampaignDeclaration declared, CampaignSetting setting) =>
    [
        DomainOf(act.DomainId), new("version", NpgsqlDbType.Text, setting.TaxonomyVersion), FormOf(declared.Form), new("pair", NpgsqlDbType.Integer, declared.PairPercent),
        new("repeat", NpgsqlDbType.Integer, declared.RepeatPercent), new("days", NpgsqlDbType.Integer, declared.RepeatDays),
        new("categories", NpgsqlDbType.Boolean, declared.CountsCategories), new("principal", NpgsqlDbType.Boolean, declared.CountsPrincipal),
        new("axes", NpgsqlDbType.Boolean, declared.CountsAxes), new("suggestion", NpgsqlDbType.Boolean, declared.Suggestion),
        new("until", NpgsqlDbType.Date, declared.Stop is CampaignStop.OnDate ? declared.StopOn : null), new("floor", NpgsqlDbType.Integer, declared.FloorPercent),
        new("seed", NpgsqlDbType.Text, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(SeedSize))), new("person", NpgsqlDbType.Bigint, act.PersonId)
    ];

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
        };
    }

    private static CampaignPerson PersonOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetString(1));

    private static Bound DomainOf(int domainId) => new("domain", NpgsqlDbType.Integer, domainId);

    private static Bound FormOf(string? form) => new("form", NpgsqlDbType.Text, form);

    private static Bound Annotation => new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation);
}
