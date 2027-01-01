namespace Core.Persistence.Content.Opinions;

/// <summary>An item of a campaign with what is recorded of it, and never a word of it.</summary>
/// <param name="Id">The item.</param>
/// <param name="Asked">How many people the campaign asked to read it.</param>
/// <param name="Readers">How many people read it; of one drawn for two, only the readings independent of each other.</param>
public sealed record StandingItem(long Id, int Asked, int Readers)
{
    /// <summary>Whether it lost its text.</summary>
    public bool Emptied { get; init; }

    /// <summary>Whether its readings diverged.</summary>
    public bool Diverged { get; init; }

    /// <summary>Whether the resolution chose a reading that decided; none while there is no resolution.</summary>
    public bool? Chosen { get; init; }

    /// <summary>Whether any of its readings decided.</summary>
    public bool Decided { get; init; }

    /// <summary>The identifiers of the reasons for not deciding, of the resolution or of the reading it chose when there is one and of the readings when not, each once.</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];
}
