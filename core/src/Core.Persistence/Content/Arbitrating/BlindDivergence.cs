namespace Core.Persistence.Content.Arbitrating;

/// <summary>A divergence as who arbitrates reads it: the item, where the readings differ and the two of them, with nothing that tells whose each is.</summary>
/// <param name="Open">The divergence, as the queue tells it.</param>
/// <param name="Readings">The two readings, in the order they are shown at every visit; none when the divergence is already resolved.</param>
/// <param name="UndecidedReasons">The codes of the reasons for not deciding of the version of the campaign, in order.</param>
public sealed record BlindDivergence(OpenDivergence Open, IReadOnlyList<BlindReading> Readings, IReadOnlyList<string> UndecidedReasons)
{
    /// <summary>Whether somebody already resolved it.</summary>
    public bool Resolved => Readings.Count == 0;
}
