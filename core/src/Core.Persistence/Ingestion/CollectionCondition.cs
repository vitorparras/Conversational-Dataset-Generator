namespace Core.Persistence.Ingestion;

/// <summary>The condition of an item in the list of the stock.</summary>
public enum CollectionCondition
{
    /// <summary>The item holds its text.</summary>
    Held,

    /// <summary>The item was emptied: its text is gone and only its record stays.</summary>
    Emptied,

    /// <summary>A request to reverse a pseudonym of the item waits for a decision.</summary>
    Reversal,
}
