using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Campaigning;

/// <summary>What two people read in each campaign and how the categories came out of the draw, for who curates and never for who annotates.</summary>
public sealed class CampaignPairings
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>Reads through the connections given.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    public CampaignPairings(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>What two people read in the campaign; null for one the domain does not hold.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign, open or closed.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<CampaignPairing?> OfAsync(int domainId, long campaign, CancellationToken cancellationToken)
    {
        Bound[] asked = [new("campaign", NpgsqlDbType.Bigint, campaign)];
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            var categories = await RowsAsync(
                scope, ContentQueries.ReadPairedCategories, asked, row => new PairedCategory(row.GetString(0), row.GetInt32(1)), cancellationToken).ConfigureAwait(false);
            return (await RowsAsync(
                scope,
                ContentQueries.ReadCampaignPairing,
                asked,
                row => new CampaignPairing(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3), row.GetInt32(4)) { Categories = categories },
                cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        }
    }
}
