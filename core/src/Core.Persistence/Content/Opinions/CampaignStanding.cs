using Core.Ingestion.Contracts.Measuring;

namespace Core.Persistence.Content.Opinions;

/// <summary>What is recorded of a campaign that the opinion on its set is given from.</summary>
/// <param name="Closed">Whether it is closed.</param>
/// <param name="Items">Every item of it.</param>
/// <param name="Measured">Whether its last measurement is of the readings as they are; false with none.</param>
public sealed record CampaignStanding(bool Closed, IReadOnlyList<StandingItem> Items, bool Measured)
{
    /// <summary>The counts the progress tells of it at the moment; none when it tells of no campaign.</summary>
    public ToldCampaign? Told { get; init; }

    /// <summary>The items read more than once, as the progress tells them; none when it hides them.</summary>
    public long? ReadTwice { get; init; }

    /// <summary>The opinions given before, the last one last.</summary>
    public IReadOnlyList<KeptOpinion> Given { get; init; } = [];

    /// <summary>What the other screens told, and the opinions before; null while the progress is still to say what it tells, when the opinion only counts on what it never holds back.</summary>
    public IReadOnlyList<CampaignScreen>? Others { get; init; }

    /// <summary>Whether every item of it is of two people.</summary>
    public bool EveryoneTwice { get; init; }

    /// <summary>The limit of the small slice the domain declares.</summary>
    public required int Limit { get; init; }
}
