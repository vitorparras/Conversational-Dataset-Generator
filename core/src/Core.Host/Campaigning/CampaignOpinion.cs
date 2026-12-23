using Core.Agreement;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Campaigning;

/// <summary>The rule of the opinion over what is recorded of a campaign.</summary>
internal static class CampaignOpinion
{
    /// <inheritdoc cref="OpinionJudging" />
    internal static string Judge(CampaignStanding standing) => ReadinessRule.Of(new ReadinessFacts(standing.Closed, [.. standing.Items.Select(Of)], standing.Measured)
    {
        Told = standing.Told is { } told ? new ToldProgress(told.Counts.Decided, told.Counts.Waiting, told.Counts.Items) : null,
        ReadTwice = standing.ReadTwice,
    }).ToText();

    /// <summary>The item as the rule places it.</summary>
    internal static ReadinessItem Of(StandingItem item) => new(item.Id, item.Asked)
    {
        IsEmptied = item.Emptied,
        Readers = item.Readers,
        Diverged = item.Diverged,
        Chosen = item.Chosen,
        Decided = item.Decided,
        Reasons = item.Reasons,
    };
}
