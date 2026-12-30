using Core.Host.Campaigning;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Measuring;
using Core.Ingestion.Measuring;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screen of the progress reads: the counts of the domain of work, under the grant of the person who asks, which the chain records, the counts of the campaign cut by the limit of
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
        counts = new ProgressCounts(source, ToldMeasurement.Telling);
        domains = new DomainListing(source);
        this.limits = limits;
    }

    internal static ProgressDesk Of(IServiceProvider provider, IReadOnlyDictionary<string, string> values) =>
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new ProgressDesk(source, MetricsConfiguration.Limits(values)) : null!;

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The counts of the domain as the screen shows them; the outcome alone when they were not read, or when the domain has no limit declared.</summary>
    internal async Task<ProgressView> ReadAsync(long reader, string domain, int domainId, CancellationToken cancellationToken)
    {
        if (!limits.TryGetValue(domain, out var limit))
        {
            return new ProgressView(ProgressOutcome.NotRecorded, null);
        }

        var read = await counts.ReadAsync(reader, domainId, limit, cancellationToken).ConfigureAwait(false);
        if (read.Outcome != ProgressOutcome.Read)
        {
            return new ProgressView(read.Outcome, null);
        }

        // A count of batches points at no item, so it is not cut.
        long[] states = [.. ProgressScreen.States.Select(state => read.Batches.GetValueOrDefault(state))];
        return new ProgressView(ProgressOutcome.Read, new SlicedCounts([.. states.Select(count => (long?)count)], states.Sum()))
        {
            Campaign = read.Campaign is { } campaign ? CampaignOf(campaign) : null,
        };
    }

    // What is told was chosen when the counts were published; each table goes with what the total leaves of it.
    internal static ProgressScreen.CampaignView CampaignOf(ProgressCampaign campaign)
    {
        var counts = campaign.Counts;
        var items = counts.Shown(CampaignNumbers.Items, counts.Items);
        long?[] advance = [counts.Shown(CampaignNumbers.Decided, counts.Decided), counts.Shown(CampaignNumbers.Waiting, counts.Waiting), counts.Shown(CampaignNumbers.Rest, counts.Rest)];
        long?[] twice = [counts.Shown(CampaignNumbers.Twice, counts.Twice), items is null ? null : counts.Shown(CampaignNumbers.Twice, counts.Items - counts.Twice)];
        return new(campaign.Number, campaign.Open, new SlicedCounts(advance, advance.Contains(null) ? null : items), new SlicedCounts(twice, twice.Contains(null) ? null : items), items)
        {
            PublishedAt = campaign.PublishedAt,
            Fell = counts.SaysFell,
        };
    }

    /// <summary>The counts as the screen shows them: of the batches by state, none when they were not read, and of the campaign.</summary>
    internal sealed record ProgressView(ProgressOutcome Outcome, SlicedCounts? Batches)
    {
        /// <summary>The campaign, cut; none with no campaign.</summary>
        public ProgressScreen.CampaignView? Campaign { get; init; }
    }
}
