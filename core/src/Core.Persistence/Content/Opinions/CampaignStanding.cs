using Core.Persistence.Ingestion;

namespace Core.Persistence.Content.Opinions;

/// <summary>What is recorded of a campaign that the opinion on its set is given from.</summary>
/// <param name="Closed">Whether it is closed.</param>
/// <param name="Items">Every item of it.</param>
/// <param name="Measured">Whether its last measurement is of the readings as they are; false with none.</param>
public sealed record CampaignStanding(bool Closed, IReadOnlyList<StandingItem> Items, bool Measured)
{
    /// <summary>The counts the progress tells of it at the moment; none when it tells of no campaign.</summary>
    public ProgressCampaign? Told { get; init; }

    /// <summary>The items read more than once, as the progress tells them; none when it hides them.</summary>
    public long? ReadTwice { get; init; }
}
