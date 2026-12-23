using Core.Agreement;
using Core.Annotation;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Campaigning;

/// <summary>What the screen of the opinion draws of the last campaign of the domain.</summary>
/// <param name="Read">The opinions kept, as they were read.</param>
public sealed record OpinionView(OpinionReading Read)
{
    /// <summary>The last opinion; none before the first.</summary>
    internal Readiness? Given { get; private init; }

    /// <summary>What may be told of its counts, given the opinions before it; none before the first.</summary>
    internal ShownReadiness? Shown { get; private init; }

    /// <summary>The items that keep the set from being ready, which only who curates is handed.</summary>
    internal IReadOnlyList<ReadinessItem> Preventing { get; private init; } = [];

    /// <summary>The results of the last measurement, told beside the answer and never part of it; none when they are hidden or not of who reads.</summary>
    internal ShownMeasurement? Measured { get; init; }

    /// <summary>The taxonomy in force, which gives the codes their captions.</summary>
    internal Taxonomy? InForce { get; init; }

    internal static OpinionView Of(OpinionReading read, int limit)
    {
        List<Readiness> given = [.. read.Kept.Select(one => Readiness.Parse(one.Text))];
        return given is not [.., var last] ? new OpinionView(read) : new OpinionView(read)
        {
            Given = last,
            Shown = ReadinessDisclosure.Of([.. given.Select(one => one.Counts)], limit),
            Preventing = [.. read.Items.Select(CampaignOpinion.Of).Where(Prevents)],
        };
    }

    private static bool Prevents(ReadinessItem item) => item switch
    {
        { State: ItemReadiness.Unread or ItemReadiness.Partial or ItemReadiness.Open } => true,
        { State: ItemReadiness.Excluded, Reason: null } => true,
        _ => false,
    };
}
