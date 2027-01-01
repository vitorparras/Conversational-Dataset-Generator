namespace Core.Agreement;

/// <summary>Where an item of a campaign stands for the opinion on the set.</summary>
public enum ItemReadiness
{
    /// <summary>It was read as the campaign asked and the readings settled it.</summary>
    Settled,

    /// <summary>Nobody read it.</summary>
    Unread,

    /// <summary>It was read by fewer people than the campaign asked.</summary>
    Partial,

    /// <summary>Its divergence waits for the arbitration.</summary>
    Open,

    /// <summary>Its divergence was resolved by choosing a reading that decided.</summary>
    Resolved,

    /// <summary>It is left out of the set.</summary>
    Excluded,
}
