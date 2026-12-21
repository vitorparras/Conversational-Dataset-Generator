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
/// The divergences of a campaign: says where each item stands, and writes the resolution of who arbitrates, once and with its event. The two readings are never touched, and the database refuses
/// the resolution of who wrote one of them.
/// </summary>
public sealed class Divergences
{
    private const int Attempts = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);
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
        plan = new RetryPlan(Attempts, cancellationToken => Task.Delay(Pause, time, cancellationToken));
    }

    /// <summary>Where each item of the campaign that still has its text stands; the ones in divergence are the queue of who arbitrates.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign, open or closed.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<CampaignItemStanding>> StandingsAsync(int domainId, long campaign, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            Bound[] values = [new("campaign", NpgsqlDbType.Bigint, campaign), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)];
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadCampaignStandings, values, StandingOf, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes what the person decided of the divergence, or says why it wrote nothing; the campaign may be closed.</summary>
    /// <param name="resolution">What was decided.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ResolutionResult> ResolveAsync(DivergenceResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return ConflictRetry.RunAsync(() => OnceAsync(resolution, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);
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

    /// <summary>Writes the resolution; false when the divergence is not there, is not of the reading chosen, or its item was emptied.</summary>
    private static async Task<bool> WrittenAsync(CustodyScope scope, DivergenceResolution resolution, CancellationToken cancellationToken)
    {
        Bound[] divergence = [new("divergence", NpgsqlDbType.Bigint, resolution.DivergenceId)];
        var pairs = await RowsAsync(scope, ContentQueries.ReadDivergencePair, divergence, row => (First: row.GetInt64(0), Second: row.GetInt64(1)), cancellationToken).ConfigureAwait(false);
        if (pairs is not [var pair] || (resolution.ChosenAnnotationId is { } chosen && chosen != pair.First && chosen != pair.Second))
        {
            return false;
        }

        long? refused = resolution.ChosenAnnotationId switch
        {
            null => null,
            var kept when kept == pair.First => pair.Second,
            _ => pair.First,
        };
        _ = await ScalarAsync(scope, (ContentQueries.InsertResolution, Values(resolution, refused)), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>The outcome a refusal by the database names; any other is a defect.</summary>
    private static ResolutionOutcome? RefusalOf(PostgresException failed) => failed.ConstraintName switch
    {
        "resolution_once" => ResolutionOutcome.AlreadyResolved,
        "resolution_not_by_an_author" => ResolutionOutcome.AuthorOfAReading,
        "resolution_motive_listed" or "resolution_reason_of_the_taxonomy" or "resolution_reason_of_the_version" => ResolutionOutcome.MotiveNotListed,
        _ => null,
    };

    private static Bound[] Values(DivergenceResolution resolution, long? refused) =>
    [
        new("domain", NpgsqlDbType.Integer, resolution.DomainId), new("divergence", NpgsqlDbType.Bigint, resolution.DivergenceId), new("person", NpgsqlDbType.Bigint, resolution.PersonId),
        new("chosen", NpgsqlDbType.Bigint, resolution.ChosenAnnotationId), new("refused", NpgsqlDbType.Bigint, refused),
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

    private static CampaignItemStanding StandingOf(NpgsqlDataReader row)
    {
        long? divergence = row.IsDBNull(1) ? null : row.GetInt64(1);
        bool? chosen = row.IsDBNull(2) ? null : row.GetBoolean(2);
        return new CampaignItemStanding(row.GetInt64(0), CampaignItemStanding.StateOf(divergence is not null, chosen, row.GetBoolean(3), row.GetBoolean(4)), divergence);
    }
}
