using Core.Agreement;
using Core.Persistence.Content.Campaigning;

namespace Core.Host.Campaigning;

/// <summary>The draw of a campaign by the rules of the agreement, which know nothing of the database.</summary>
internal static class CampaignDraws
{
    /// <summary>The arithmetic the opening and the redistribution ask for.</summary>
    internal static readonly CampaignDrawing Drawing = new(
        (seed, people, readers, percent, names) => CampaignDraw.Of(new DrawSeed(seed, names), people, readers, percent),
        CampaignDraw.Pairable,
        CampaignDraw.LargestShare,
        (seed, person, drawn, percent, names) =>
            CampaignDraw.Returning(new DrawSeed(seed, names), person, [.. drawn.Select(item => new DrawnItem(item.ItemId, item.ReadBefore, item.Replicated))], percent));
}
