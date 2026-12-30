using Core.Agreement;
using Core.Export;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Dating;
using Core.Ingestion.Contracts.Sanitizing;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>
/// What is recorded of a campaign as the rule of what leaves takes it: the opinion and the reason of each item left out are the ones of the rule of the opinion, but for the item whose resolution
/// chose a reading that did not decide, which the opinion counts as resolved and the set leaves out.
/// </summary>
internal static class ReleaseStanding
{
    internal static ExportStanding Of(ExportFacts facts, ShiftStanding shift, IEnumerable<string> steps)
    {
        var placed = facts.Items.Select(item => (Kept: item, Item: CampaignOpinion.Of(item.Standing))).ToList();
        return new ExportStanding(facts.Version, OpinionOf(facts), [.. placed.Select(item => ItemOf(item.Kept, item.Item.Reason ?? ReasonOfTheChosen(item.Kept)))])
        {
            Versions = [.. facts.Versions.Select(version => new ExportVersion(version.Name, version.Categories, version.AxisValues) { HasText = version.HasText })],
            Shift = shift,
            StepsWithoutACase = SanitizationCases.StepsWithoutACase(steps),
            Pending = [.. placed.Where(item => IsPending(item.Item)).Select(item => item.Kept.Code)],
            OpenReports = facts.OpenReports,
            HeldTexts = facts.Items.Count(item => item.Held),
            StaleSpans = facts.StaleSpans,
        };
    }

    /// <summary>How the shift read of the domain stands; none is one still to be drawn.</summary>
    internal static ShiftStanding Of(DateShiftReading? kept) => kept switch
    {
        null => ShiftStanding.NotDrawn,
        { Shift: null } => ShiftStanding.Lost,
        _ => ShiftStanding.Kept,
    };

    // An item left out with nothing recorded of why holds the opinion back as one still to be read does.
    private static bool IsPending(ReadinessItem item) =>
        item is { State: ItemReadiness.Unread or ItemReadiness.Partial or ItemReadiness.Open } or { State: ItemReadiness.Excluded, Reason: null };

    private static OpinionStanding OpinionOf(ExportFacts facts) => facts switch
    {
        { Opinion: null } => OpinionStanding.None,
        { OpinionIsCurrent: false } => OpinionStanding.Outdated,
        _ => Readiness.Parse(facts.Opinion.Text).IsReady ? OpinionStanding.Ready : OpinionStanding.NotReady,
    };

    private static string? ReasonOfTheChosen(ExportedItem kept) => kept.ChosenReason is { } reason ? ReadinessItem.OfTheTaxonomy + reason : null;

    private static ExportItem ItemOf(ExportedItem kept, string? leftOut) => new(kept.Code, kept.Condition)
    {
        TextDigest = kept.TextDigest,
        ReadingsDigest = kept.ReadingsDigest,
        LeftOut = leftOut,
        IsEmptied = kept.Standing.Emptied,
        Categories = kept.Categories,
        Labels = kept.Labels,
    };
}
