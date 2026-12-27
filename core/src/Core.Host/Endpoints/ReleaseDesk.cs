using Core.Export;
using Core.Host.Releasing;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>What the screens of the request to export ask of the server, each request recomputed whole and sealed with the master key read at that moment.</summary>
internal sealed class ReleaseDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly ReleaseSelections selections;
    private readonly TimeProvider time;
    private readonly DomainListing domains;

    private ReleaseDesk(IServiceProvider startup, NpgsqlDataSource source, ReleaseSelections selections, TimeProvider time)
    {
        this.startup = startup;
        this.source = source;
        this.selections = selections;
        this.time = time;
        domains = new DomainListing(source);
    }

    /// <summary>The desk of the root; none when no database was declared.</summary>
    /// <param name="provider">The container of the host.</param>
    internal static ReleaseDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source && provider.GetService<ReleaseSelections>() is { } selections
            ? new ReleaseDesk(startup, source, selections, provider.GetRequiredService<TimeProvider>())
            : null!;
    }

    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    internal Task<ExportPage> RequestsAsync(CampaignAct act, int page, CancellationToken cancellationToken) => ExportListing.RequestsAsync(source, act, page, cancellationToken);

    /// <summary>The campaign of the domain that closed last, measured by what was asked; none when no campaign closed.</summary>
    internal async Task<ReleaseView?> ReadAsync(int domainId, ExportAsked? asked, CancellationToken cancellationToken)
    {
        var request = asked is not null && selections.Knows(asked.Condition) ? new ExportRequest(asked.Condition, asked.LeavesOut) : null;
        return await ExportListing.LastClosedAsync(source, domainId, cancellationToken).ConfigureAwait(false) is { } campaign
            ? await selections.OfAsync(domainId, campaign, request, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>Keeps the request over what was just measured; none when the key cannot be read.</summary>
    internal async Task<CampaignResult?> AskAsync(CampaignAct act, ReleaseView view, ExportAsked asked, CancellationToken cancellationToken)
    {
        using var reading = await startup.GetRequiredService<IMasterKeySource>().ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return null;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        var draft = new ExportRequestDraft
        {
            Campaign = view.Campaign.Id,
            Condition = asked.Condition,
            LeavesOut = asked.LeavesOut,
            Digest = view.Selection.Digest!,
            Counts = CountsOf(view.Selection),
            Recipient = asked.Recipient,
            Contract = asked.Contract
        };
        return await CompositionRoot.ExportRequestsOf(source, content, time).AskAsync(act, draft, cancellationToken).ConfigureAwait(false);
    }

    private static ExportRequestCounts CountsOf(ExportSelection selection) => new()
    {
        Items = selection.Items.Count,
        LeftOut = selection.LeftOut.ToDictionary(count => count.Name, count => count.Items, StringComparer.Ordinal),
        Categories = selection.Categories.ToDictionary(count => count.Name, count => count.Items, StringComparer.Ordinal),
        Floors = new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            [nameof(ExportFloors.Items)] = selection.Items.Count,
            [nameof(ExportFloors.PerCategory)] = selection.Categories.Select(category => category.Items).DefaultIfEmpty().Min(),
            [nameof(ExportFloors.Ratio)] = ReleaseObstacles.Shown(selection.Ratio ?? 0)
        }
    };
}
