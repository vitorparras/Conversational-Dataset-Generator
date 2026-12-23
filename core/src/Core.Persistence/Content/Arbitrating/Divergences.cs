using System.Data;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Arbitrating;

/// <summary>
/// The divergences of a domain: tells who arbitrates what waits, gives the two readings without whose they are, and writes the resolution, once and with its event. The two readings are never touched, and the database refuses
/// the resolution of who wrote one of them.
/// </summary>
public sealed class Divergences
{
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The divergences over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    public Divergences(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Where each item of the campaign that still has its text stands; none to who does not arbitrate in the domain.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign, open or closed.</param>
    /// <param name="personId">Who asks.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<CampaignItemStanding>> StandingsAsync(int domainId, long campaign, long personId, CancellationToken cancellationToken)
    {
        Bound[] values = [new("campaign", NpgsqlDbType.Bigint, campaign), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)];
        return await AsTheSystemAsync(
            (domainId, personId), async scope => await RowsAsync(scope, ContentQueries.ReadCampaignStandings, values, StandingOf, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false) ?? [];
    }

    /// <summary>What waits for the person in the domain, over every campaign and a page at a time, and what was found undecidable there; empty to who does not arbitrate in it.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">Who asks; the divergence of an item they annotated is left out.</param>
    /// <param name="asked">The page of them.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<WaitingDivergences> QueueAsync(int domainId, long personId, DivergenceRequest asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(asked.Take);
        Bound person = new("person", NpgsqlDbType.Bigint, personId);
        return await AsTheSystemAsync(
            (domainId, personId),
            async scope =>
            {
                var totals = await RowsAsync(scope, ContentQueries.ReadOpenDivergenceTotals, [person], TotalOf, cancellationToken).ConfigureAwait(false);
                var pages = Math.Max(1, (totals.Sum(campaign => campaign.Items) + asked.Take - 1) / asked.Take);
                var page = Math.Clamp(asked.Page, 1, pages);
                Bound[] values = [person, new("take", NpgsqlDbType.Integer, asked.Take), new("skip", NpgsqlDbType.Integer, (page - 1) * asked.Take)];
                var open = await RowsAsync(scope, ContentQueries.ReadOpenDivergences, values, OpenOf, cancellationToken).ConfigureAwait(false);
                var undecidable = await RowsAsync(scope, ContentQueries.ReadUndecidableCounts, [], UndecidableOf, cancellationToken).ConfigureAwait(false);
                return new WaitingDivergences(totals, open, undecidable) { Page = page, PageCount = pages };
            },
            cancellationToken).ConfigureAwait(false) ?? new WaitingDivergences([], [], []);
    }

    /// <summary>
    /// The divergence with its two readings, from the function of the database that says nothing of whose they are; null when the domain holds no such divergence of an item that still has its text, or the person
    /// does not arbitrate in it or annotated the item.
    /// </summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="divergence">The divergence.</param>
    /// <param name="personId">Who asks.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<BlindDivergence?> ReadAsync(int domainId, long divergence, long personId, CancellationToken cancellationToken)
    {
        Bound of = new("divergence", NpgsqlDbType.Bigint, divergence);
        return AsTheSystemAsync(
            (domainId, personId),
            async scope =>
            {
                var told = await RowsAsync(
                    scope, ContentQueries.ReadOneDivergence, [of, new("person", NpgsqlDbType.Bigint, personId)], row => (Open: OpenOf(row), Reasons: LinesOf(row, 5)), cancellationToken).ConfigureAwait(false);
                if (told is not [var one])
                {
                    return null;
                }

                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
                var readings = await RowsAsync(scope, ContentQueries.ReadBlindReadings, [of], BlindOf, cancellationToken).ConfigureAwait(false);
                return new BlindDivergence(one.Open, readings, one.Reasons);
            },
            cancellationToken);
    }

    /// <summary>Writes what the person decided of the divergence, or says why it wrote nothing; the campaign may be closed.</summary>
    /// <param name="resolution">What was decided.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ResolutionResult> ResolveAsync(DivergenceResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return ConflictRetry.RunAsync(() => OnceAsync(resolution, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);
    }

    /// <summary>What the reading answers in the name of the system, which reaches past the policies, once the person is known to arbitrate in the domain; null when they do not.</summary>
    private async Task<T?> AsTheSystemAsync<T>((int Domain, long Person) asking, Func<CustodyScope, Task<T?>> read, CancellationToken cancellationToken)
        where T : class
    {
        // One snapshot for all the statements, so that a resolution written in between is not told as something else.
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(asking.Person), asking.Domain, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if (!await DomainFunction.IsArbitrationAsync(scope, asking.Person, asking.Domain, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), asking.Domain, cancellationToken).ConfigureAwait(false);
            return await read(scope).ConfigureAwait(false);
        }
    }

    private async Task<ResolutionResult> OnceAsync(DivergenceResolution resolution, CancellationToken cancellationToken)
    {
        var arbitrates = false;
        try
        {
            var recorded = await CustodyTransaction.AppendAfterAsync(
                dataSource,
                async scope =>
                {
                    await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(resolution.PersonId), resolution.DomainId, cancellationToken).ConfigureAwait(false);
                    arbitrates = await DomainFunction.IsArbitrationAsync(scope, resolution.PersonId, resolution.DomainId, cancellationToken).ConfigureAwait(false);
                    return arbitrates && await WrittenAsync(scope, resolution, cancellationToken).ConfigureAwait(false)
                        ? CustodyEvent.DivergenceResolved(resolution.PersonId, resolution.DivergenceId)
                        : null;
                },
                cancellationToken).ConfigureAwait(false);
            return recorded switch
            {
                null => new ResolutionResult(arbitrates ? ResolutionOutcome.NotFound : ResolutionOutcome.NotArbitrator),
                { Outcome: CustodyOutcome.Appended } => new ResolutionResult(ResolutionOutcome.Resolved),
                _ => new ResolutionResult(ResolutionOutcome.NotRecorded) { Refusal = recorded },
            };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ResolutionResult(ResolutionOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException failed) when (RefusalOf(failed) is { } outcome)
        {
            return new ResolutionResult(outcome);
        }
    }

    /// <summary>Writes the resolution; false when the divergence is not there, shows no reading in the place chosen, or its item was emptied.</summary>
    private static async Task<bool> WrittenAsync(CustodyScope scope, DivergenceResolution resolution, CancellationToken cancellationToken)
    {
        Bound[] divergence = [new("divergence", NpgsqlDbType.Bigint, resolution.DivergenceId)];
        var pairs = await RowsAsync(scope, ContentQueries.ReadDivergencePair, divergence, row => (First: row.GetInt64(0), Second: row.GetInt64(1)), cancellationToken).ConfigureAwait(false);
        if (pairs is not [var pair] || resolution.ChosenReading is not (null or 1 or 2))
        {
            return false;
        }

        (long? Chosen, long? Refused) decided = resolution.ChosenReading switch
        {
            null => (null, null),
            1 => (pair.First, pair.Second),
            _ => (pair.Second, pair.First),
        };
        _ = await ScalarAsync(scope, (ContentQueries.InsertResolution, Values(resolution, decided)), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>The outcome a refusal by the database names; any other is a defect.</summary>
    private static ResolutionOutcome? RefusalOf(PostgresException failed) => failed.ConstraintName switch
    {
        "resolution_once" => ResolutionOutcome.AlreadyResolved,
        "resolution_of_item_with_text" => ResolutionOutcome.NotFound,
        "resolution_not_by_an_author" => ResolutionOutcome.AuthorOfAReading,
        "resolution_motive_listed" or "resolution_reason_of_the_taxonomy" or "resolution_reason_of_the_version" => ResolutionOutcome.MotiveNotListed,
        _ => null,
    };

    private static Bound[] Values(DivergenceResolution resolution, (long? Chosen, long? Refused) decided) =>
    [
        new("domain", NpgsqlDbType.Integer, resolution.DomainId), new("divergence", NpgsqlDbType.Bigint, resolution.DivergenceId), new("person", NpgsqlDbType.Bigint, resolution.PersonId),
        new("chosen", NpgsqlDbType.Bigint, decided.Chosen), new("refused", NpgsqlDbType.Bigint, decided.Refused),
        new("motive", NpgsqlDbType.Text, CodeOf(resolution.Motive)),
        new("reason", NpgsqlDbType.Text, resolution.UndecidedReason),
    ];

    private static string CodeOf(ResolutionMotive motive) => motive switch
    {
        ResolutionMotive.OtherDoesNotFit => "other_does_not_fit",
        ResolutionMotive.DefinitionAmbiguous => "definition_ambiguous",
        ResolutionMotive.OtherLackedContext => "other_lacked_context",
        ResolutionMotive.Other => "other",
        ResolutionMotive.NeitherFits => "neither_fits",
        ResolutionMotive.TaxonomyReason => "taxonomy_reason",
        _ => throw new ArgumentOutOfRangeException(nameof(motive), motive, "The motive is not one of the list."),
    };

    private static OpenDivergence OpenOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetInt64(1), row.GetInt32(2), LinesOf(row, 3), row.GetFieldValue<DateTimeOffset>(4));

    private static CampaignDivergences TotalOf(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetInt32(1), row.GetFieldValue<DateTimeOffset>(2));

    private static UndecidableCount UndecidableOf(NpgsqlDataReader row) => new(row.GetInt32(0), row.IsDBNull(1) ? null : row.GetString(1), row.GetInt32(2));

    private static BlindReading BlindOf(NpgsqlDataReader row)
    {
        var (starts, ends, stale) = (row.GetFieldValue<int[]>(5), row.GetFieldValue<int[]>(6), row.GetFieldValue<bool[]>(7));
        return new BlindReading(
            LinesOf(row, 0),
            row.IsDBNull(1) ? null : row.GetString(1),
            !row.IsDBNull(2) && row.GetBoolean(2),
            LinesOf(row, 3).Select(line => line.Split('/')).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal),
            [.. starts.Select((start, place) => new BlindSupport(start, ends[place], stale[place]))])
        {
            UndecidedReason = row.IsDBNull(4) ? null : row.GetString(4),
        };
    }

    private static string[] LinesOf(NpgsqlDataReader row, int column) => row.IsDBNull(column) ? [] : row.GetString(column).Split('\n');

    private static CampaignItemStanding StandingOf(NpgsqlDataReader row)
    {
        long? divergence = row.IsDBNull(1) ? null : row.GetInt64(1);
        bool? chosen = row.IsDBNull(2) ? null : row.GetBoolean(2);
        return new CampaignItemStanding(row.GetInt64(0), CampaignItemStanding.StateOf(divergence is not null, chosen, row.GetBoolean(3), row.GetBoolean(4)), divergence);
    }
}
