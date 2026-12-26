using System.Data;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The assignment of a campaign as who curates it sees it: how many items each code has, what was left by who no longer annotates, the new draw of it among the others, and the name behind one code,
/// which is only given once the chain has recorded who asked.
/// </summary>
public sealed class CampaignAssignments
{
    private readonly NpgsqlDataSource dataSource;
    private readonly CampaignDrawing drawing;
    private readonly CampaignWriting writing;

    /// <summary>The assignments over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    /// <param name="drawing">The arithmetic of the draw.</param>
    public CampaignAssignments(NpgsqlDataSource dataSource, TimeProvider time, CampaignDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(drawing);
        this.dataSource = dataSource;
        this.drawing = drawing;
        writing = new CampaignWriting(dataSource, time);
    }

    /// <summary>Who has what of the campaign open in the domain or, with none open, of the last one closed; null when none was ever opened.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<AssignmentBoard?> BoardAsync(int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if ((await RowsAsync(scope, ContentQueries.ReadLatestCampaign, [], row => new AssignmentBoard(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(14)) { ByCode = row.GetBoolean(18) }, cancellationToken).ConfigureAwait(false))
                .SingleOrDefault() is not { } latest)
            {
                return null;
            }

            var of = Of(latest.Campaign);
            var draws = await DrawsAsync(scope, of, cancellationToken).ConfigureAwait(false);
            var (items, pairs) = (await RowsAsync(scope, ContentQueries.ReadAssignedTotals, of, row => (row.GetInt32(0), row.GetInt32(1)), cancellationToken).ConfigureAwait(false)).SingleOrDefault();
            return latest with
            {
                Items = items,
                Pairs = pairs,
                Shares = await RowsAsync(scope, ContentQueries.ReadAssignmentShares, of, ShareOf, cancellationToken).ConfigureAwait(false),
                Draws = draws,
                Receives = latest.Open ? (await Redistribution.DrawAsync(scope, drawing, draws, of, cancellationToken).ConfigureAwait(false)).Received() : []
            };
        }
    }

    /// <summary>
    /// Draws again the readings left in the campaign among who still annotates in it, and writes them with their events. What was annotated, and what each of them has, stays; who no longer annotates
    /// loses the assignments still in force.
    /// </summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="campaign">The campaign, which must be the one open in the domain.</param>
    /// <param name="division">The division the person confirmed; when the draw gives another, or nobody can receive, nothing is written.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CampaignResult> RedistributeAsync(CampaignAct act, long campaign, string division, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(division);
        var unwritten = new CampaignResult(CampaignOutcome.NotOpen);
        return writing.RunAsync(
            act,
            async scope =>
            {
                unwritten = new CampaignResult(CampaignOutcome.NotOpen);
                if (await ScalarAsync(scope, (ContentQueries.ReadOpenCampaign, []), cancellationToken).ConfigureAwait(false) is not long open || open != campaign)
                {
                    return null;
                }

                // The system reads who annotated what, since an annotation of another is hidden from a person, and the person writes.
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), act.DomainId, cancellationToken).ConfigureAwait(false);
                var of = Of(campaign);
                var draws = await DrawsAsync(scope, of, cancellationToken).ConfigureAwait(false);
                var drawn = await Redistribution.DrawAsync(scope, drawing, draws, of, cancellationToken).ConfigureAwait(false);
                var received = drawn.Received();
                if (received.Count == 0 || AssignmentBoard.DivisionOf(drawn.Left, received) != division)
                {
                    unwritten = new CampaignResult(CampaignOutcome.Changed);
                    return null;
                }

                // Before the daily round does it: whoever comes back would hold again what is now given to another, a pair nobody drew.
                if (await RemoveEndedAsync(scope, of, cancellationToken).ConfigureAwait(false) is { } unremoved)
                {
                    unwritten = new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = unremoved };
                    return null;
                }

                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
                if (await drawn.WriteAsync(scope, act, campaign, cancellationToken).ConfigureAwait(false) is { } refused)
                {
                    unwritten = new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = refused };
                    return null;
                }

                return CustodyEvent.CampaignRedistributed(act.PersonId, campaign);
            },
            () => unwritten,
            cancellationToken);
    }

    /// <summary>How many times the person already looked the code up: what the page that asks for the name says it has seen.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="campaign">The campaign, open or closed.</param>
    /// <param name="label">The code.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<long> LookupsAsync(CampaignAct act, long campaign, string label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(label);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return (await HolderAsync(transaction.AsCustodyScope(), act, new LabelAsked(campaign, label, Seen: 0), cancellationToken).ConfigureAwait(false))?.Lookups ?? 0;
        }
    }

    /// <summary>The name behind one code of the campaign, recorded in the chain as looked up by the person; without the record there is no name.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="asked">The code asked about; when the person looked it up after the page was opened, as a page sent again does, nothing is recorded and no name comes.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<LabelLookup> LookUpAsync(CampaignAct act, LabelAsked asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(asked);
        LabelHolder? holder = null;
        var recorded = await writing.RunAsync(
            act,
            async scope =>
            {
                holder = await HolderAsync(scope, act, asked, cancellationToken).ConfigureAwait(false);
                return holder?.Lookups == asked.Seen ? CustodyEvent.CampaignLabelRead(act.PersonId, asked.Campaign, holder.Id) : null;
            },
            () => new CampaignResult(holder is null ? CampaignOutcome.LabelUnknown : CampaignOutcome.Changed),
            cancellationToken).ConfigureAwait(false);
        return recorded.Outcome == CampaignOutcome.Done ? new LabelLookup(CampaignOutcome.Done, holder?.Name, holder?.At ?? default) : new LabelLookup(recorded.Outcome);
    }

    private static async Task<LabelHolder?> HolderAsync(CustodyScope scope, CampaignAct act, LabelAsked asked, CancellationToken cancellationToken)
    {
        Bound[] values = [new("campaign", NpgsqlDbType.Bigint, asked.Campaign), new("label", NpgsqlDbType.Text, asked.Label), new("asker", NpgsqlDbType.Bigint, act.PersonId)];
        return (await RowsAsync(
            scope, ContentQueries.ReadLabelHolder, values, row => new LabelHolder(row.GetInt64(0), row.GetString(1), row.GetFieldValue<DateTimeOffset>(2), row.GetInt64(3)), cancellationToken)
            .ConfigureAwait(false)).SingleOrDefault();
    }

    /// <summary>Removes, as the system declared, the assignments in force of the people of the campaign who no longer annotate, by the rule of the grant that ended; the answer of the chain that refused one, or none.</summary>
    private static async Task<CustodyResult?> RemoveEndedAsync(CustodyScope scope, Bound[] of, CancellationToken cancellationToken)
    {
        foreach (var grant in await RowsAsync(scope, ContentQueries.ReadEndedReaderGrants, of, row => row.GetInt64(0), cancellationToken).ConfigureAwait(false))
        {
            if (await AssignmentRule.OnGrantAsync(scope, grant, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return refused;
            }
        }

        return null;
    }

    private static Task<List<AssignmentDraw>> DrawsAsync(CustodyScope scope, Bound[] of, CancellationToken cancellationToken) =>
        RowsAsync(scope, ContentQueries.ReadCampaignDraws, of[..1], row => new AssignmentDraw(row.GetString(0), row.GetFieldValue<DateTimeOffset>(1)), cancellationToken);

    private static AssignmentShare ShareOf(NpgsqlDataReader row) =>
        new(row.GetString(0), row.GetBoolean(1), row.GetInt32(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5));

    private static Bound[] Of(long campaign) => [new("campaign", NpgsqlDbType.Bigint, campaign), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)];

    private sealed record LabelHolder(long Id, string Name, DateTimeOffset At, long Lookups);
}
