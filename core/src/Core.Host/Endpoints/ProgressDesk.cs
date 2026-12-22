using Core.Host.Screens;
using Core.Ingestion.Measuring;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screen of the progress reads: the counts of the domain of work, under the grant of the person who asks, which the chain records, the counts of items cut by the limit of
/// the small slice the configuration declares for that domain. A domain with no limit declared shows nothing.
/// </summary>
internal sealed class ProgressDesk
{
    private readonly ProgressCounts counts;
    private readonly DomainListing domains;
    private readonly IReadOnlyDictionary<string, int> limits;

    /// <summary>The desk over the data source and the limit of each domain, by its name.</summary>
    internal ProgressDesk(NpgsqlDataSource source, IReadOnlyDictionary<string, int> limits)
    {
        counts = new ProgressCounts(source);
        domains = new DomainListing(source);
        this.limits = limits;
    }

    internal static ProgressDesk Of(IServiceProvider provider, IReadOnlyDictionary<string, string> values) =>
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new ProgressDesk(source, MetricsConfiguration.Limits(values)) : null!;

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The counts of the domain, or of one batch of it, as the screen shows them; the outcome alone when they were not read, or when the domain has no limit declared.</summary>
    internal async Task<ProgressView> ReadAsync(long reader, string domain, int domainId, long? batchId, CancellationToken cancellationToken)
    {
        if (!limits.TryGetValue(domain, out var limit))
        {
            return new ProgressView(ProgressOutcome.NotRecorded, null, null);
        }

        var read = await counts.ReadAsync(reader, domainId, batchId, limit, cancellationToken).ConfigureAwait(false);
        if (read.Outcome != ProgressOutcome.Read)
        {
            return new ProgressView(read.Outcome, null, null);
        }

        var ofEachBatch = read.ConditionsByBatch.Values.Select(ofTheBatch => (IReadOnlyList<long>)[.. ProgressScreen.Conditions.Select(condition => ofTheBatch.GetValueOrDefault(condition))]).ToArray();
        var items = batchId is null
            ? SmallSliceRule.OfBatches(ofEachBatch, ProgressScreen.Conditions.Length, limit)
            : SmallSliceRule.WithTotalKnown([.. ProgressScreen.Conditions.Select(condition => read.Conditions.GetValueOrDefault(condition))], limit);

        // A count of batches points at no item, so it is not cut.
        long[] states = [.. ProgressScreen.States.Select(state => read.Batches.GetValueOrDefault(state))];
        var batches = batchId is null ? new SlicedCounts([.. states.Select(count => (long?)count)], states.Sum()) : null;
        return new ProgressView(ProgressOutcome.Read, items, batches) { PublishedAt = read.PublishedAt, Campaign = read.Campaign is { } campaign ? CampaignOf(campaign, limit) : null };
    }

    // The campaign says how many items it has, so each count is cut with what that total leaves of it; a total below the limit hides too (0080).
    internal static ProgressScreen.CampaignView CampaignOf(ProgressCampaign campaign, int limit)
    {
        // The items read twice sit beside every count of items measured the agreement screen may show: closer than the limit, subtracting the two would give back the few between (0088).
        var twice = SmallSliceRule.WithTotalKnown([campaign.Twice, campaign.Items - campaign.Twice], limit);
        if (!(campaign.Measured ?? []).All(measured => SmallSliceRule.ShowsBeside(campaign.Twice, measured, limit)))
        {
            twice = new SlicedCounts([null, null], null) { Along = [.. twice.Along, .. Enumerable.Range(0, 2).Where(part => twice.Parts[part] is not null)] };
        }

        return new(campaign.Number, campaign.Open, campaign.PairPercent,
            SmallSliceRule.WithTotalKnown([campaign.Decided, campaign.Waiting, campaign.Items - campaign.Decided - campaign.Waiting], limit), twice,
            campaign.Items is > 0 and var items && items < limit ? null : campaign.Items);
    }

    /// <summary>The counts as the screen shows them: of the items by condition and, of the domain whole, of the batches by state and of the campaign, with when they were published.</summary>
    internal sealed record ProgressView(ProgressOutcome Outcome, SlicedCounts? Items, SlicedCounts? Batches)
    {
        /// <summary>When the latest of the counts was published; none when nothing was counted.</summary>
        public DateTimeOffset? PublishedAt { get; init; }

        /// <summary>The campaign, cut; none with no campaign, or for one batch.</summary>
        public ProgressScreen.CampaignView? Campaign { get; init; }
    }
}
