using Core.Export;
using Core.Persistence.Content.Exporting;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>Says what would leave of a campaign, or everything that stops it, by what the configuration declares.</summary>
internal sealed class ReleaseSelections
{
    private readonly NpgsqlDataSource source;
    private readonly DomainShifts shifts;
    private readonly IReadOnlyList<string> conditions;
    private readonly Func<string, ExportFloors> floors;

    /// <summary>Keeps what the selection is made with.</summary>
    /// <param name="source">The source with the credential of the application.</param>
    /// <param name="shifts">How the shift of the dates of a domain stands.</param>
    /// <param name="conditions">The conditions the installation knows, the strictest first.</param>
    /// <param name="floors">The limits of sufficiency of a domain, by its name.</param>
    internal ReleaseSelections(NpgsqlDataSource source, DomainShifts shifts, IReadOnlyList<string> conditions, Func<string, ExportFloors> floors)
    {
        this.source = source;
        this.shifts = shifts;
        this.conditions = conditions;
        this.floors = floors;
    }

    /// <summary>Whether the installation knows the condition.</summary>
    internal bool Knows(string condition) => conditions.Contains(condition, StringComparer.Ordinal);

    /// <summary>What would leave of the campaign as it is asked, or under the strictest condition, which covers everything, when nothing was asked yet. Who asks has to be judged before.</summary>
    internal async Task<ReleaseView?> OfAsync(int domainId, ClosedCampaign campaign, ExportRequest? request, CancellationToken cancellationToken)
    {
        if (await ExportReading.ReadAsync(source, domainId, campaign.Id, cancellationToken).ConfigureAwait(false) is not { } facts)
        {
            return null;
        }

        var limits = floors(facts.Domain);
        var standing = ReleaseStanding.Of(
            facts, await shifts.OfAsync(domainId, cancellationToken).ConfigureAwait(false), CompositionRoot.StepsOf().Order.Select(step => step.Name));
        return new ReleaseView(campaign, ExportRule.Of(standing, request ?? new ExportRequest(conditions[0], LeavesOut: false), conditions, limits), limits)
        {
            Conditions = conditions,
            OpinionAt = facts.Opinion?.IssuedAt
        };
    }
}
