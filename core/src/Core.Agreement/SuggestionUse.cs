namespace Core.Agreement;

/// <summary>What became of the suggestions, over the readings of items.</summary>
/// <param name="Offered">Whether the campaign showed a suggestion; when it did not, the result without the accepted ones is the same, for there was nothing to accept.</param>
/// <param name="Accepted">The readings that are the suggestion unchanged.</param>
/// <param name="Corrected">The readings that changed the suggestion in part.</param>
/// <param name="Created">The readings with nothing of a suggestion.</param>
/// <param name="OnlyAccepted">The items whose every reading is a suggestion accepted unchanged, which the result without them does not have.</param>
public sealed record SuggestionUse(bool Offered, int Accepted, int Corrected, int Created, int OnlyAccepted)
{
    /// <summary>The part of the readings accepted unchanged; none when no suggestion was offered or nothing was read.</summary>
    public Fraction? AcceptedRate => Rate(Accepted);

    /// <summary>The part of the readings corrected; none in the same cases.</summary>
    public Fraction? CorrectedRate => Rate(Corrected);

    /// <summary>The part of the readings created; none in the same cases.</summary>
    public Fraction? CreatedRate => Rate(Created);

    /// <summary>The denominator of the three rates.</summary>
    public int Readings => Accepted + Corrected + Created;

    private Fraction? Rate(int readings) => Offered && Readings > 0 ? Fraction.Of(readings, Readings) : null;
}
