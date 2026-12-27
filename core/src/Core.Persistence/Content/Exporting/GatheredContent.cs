namespace Core.Persistence.Content.Exporting;

/// <summary>What the files of an export are made of, all of it as it was at one moment.</summary>
public sealed record GatheredContent
{
    /// <summary>The name of the domain of the campaign.</summary>
    public required string Domain { get; init; }

    /// <summary>The items that leave whole, with their texts.</summary>
    public IReadOnlyList<GatheredItem> Items { get; init; } = [];

    /// <summary>The material of every item in some file, by its code; its number never leaves.</summary>
    public required IReadOnlyDictionary<string, long> Batches { get; init; }

    /// <summary>
    /// What the reversal maps say was in the texts, by the code of each item in some file, for the audit alone: no file is made of it. An item without a map has an empty list, and one whose
    /// map does not open is not here.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyCollection<string>> Names { get; init; } = new Dictionary<string, IReadOnlyCollection<string>>();

    /// <summary>Every reading of those items and of the materials some item leaves whole of.</summary>
    public required IReadOnlyList<GatheredReading> Readings { get; init; }

    /// <summary>The readings of a whole material no item leaves whole of, which are not among those.</summary>
    public required int WholeReadingsLeftOut { get; init; }

    /// <summary>The spans of support left behind by a new text, which are in none of those readings.</summary>
    public required int StaleSupports { get; init; }

    /// <summary>What arbitration decided of those items.</summary>
    public required IReadOnlyList<GatheredResolution> Resolutions { get; init; }

    /// <summary>The campaign.</summary>
    public required GatheredCampaign Campaign { get; init; }
}
