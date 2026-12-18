namespace Core.Agreement;

/// <summary>How the pairs of readings of an item turn into the credit of the item.</summary>
public enum ItemCredit
{
    /// <summary>The mean of the pairs: every item counts one, however many people read it.</summary>
    MeanOfPairs,

    /// <summary>The mean of the pairs, the item counting as many times as it has readings: the same as one per item when all have two.</summary>
    MeanOfPairsPerReading,
}
