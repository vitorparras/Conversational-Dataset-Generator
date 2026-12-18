namespace Core.Agreement;

/// <summary>How the pairs of readings of an item turn into the credit of the item.</summary>
public enum ItemCredit
{
    /// <summary>The mean of the pairs: every item counts one, however many people read it.</summary>
    MeanOfPairs,
}
