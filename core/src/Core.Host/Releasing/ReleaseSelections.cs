using Core.Export;
using Core.Persistence.Content.Exporting;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>Says what would leave of a campaign, or everything that stops it, by what the configuration declares.</summary>
/// <param name="source">The source with the credential of the application.</param>
/// <param name="conditions">The conditions the installation knows, the strictest first.</param>
/// <param name="floors">The limits of sufficiency of a domain, by its name.</param>
internal sealed class ReleaseSelections(NpgsqlDataSource source, IReadOnlyList<string> conditions, Func<string, ExportFloors> floors)
{
    /// <summary>The selection; null when the domain has no campaign with that number. Who asks has to be judged before.</summary>
    internal async Task<ExportSelection?> OfAsync(int domainId, long campaign, ExportRequest request, CancellationToken cancellationToken) =>
        await ExportReading.ReadAsync(source, domainId, campaign, cancellationToken).ConfigureAwait(false) is { } facts
            ? ExportRule.Of(ReleaseStanding.Of(facts), request, conditions, floors(facts.Domain))
            : null;
}
