namespace Core.Ingestion.Contracts.Measuring;

/// <summary>The counts of the campaign the progress may tell and, after them, the ones the opinion may.</summary>
[Flags]
public enum CampaignNumbers
{
    /// <summary>None of them.</summary>
    None = 0,

    /// <summary>The items everyone read, with no divergence left.</summary>
    Decided = 1,

    /// <summary>The items someone read and someone did not yet.</summary>
    Waiting = 2,

    /// <summary>The items more than one person read.</summary>
    Twice = 4,

    /// <summary>The items of the campaign.</summary>
    Items = 8,

    /// <summary>The rest of the total, which no row of the screen says and the other counts give.</summary>
    Rest = 16,

    /// <summary>The items somebody still has to read.</summary>
    Missing = 32,

    /// <summary>The items whose divergence waits.</summary>
    Open = 64,

    /// <summary>The items whose divergence was resolved by choosing a reading that decided.</summary>
    Resolved = 128,

    /// <summary>The items of the set, without the ones left out.</summary>
    Kept = 256,

    /// <summary>The items left out for a reason, all together, without the ones that lost their text.</summary>
    LeftOut = 512,
}
