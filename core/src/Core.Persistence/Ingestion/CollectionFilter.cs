namespace Core.Persistence.Ingestion;

/// <summary>Which items of the domain of work to list, in a page the server cuts.</summary>
public sealed record CollectionFilter
{
    /// <summary>Only the items of this batch; null for any.</summary>
    public long? Batch { get; init; }

    /// <summary>The one item to show, as its screen asks; none for every item.</summary>
    public long? Item { get; init; }

    /// <summary>Only the items in this condition; null for any.</summary>
    public CollectionCondition? Condition { get; init; }

    /// <summary>Only the items of this form, by its code (decision 0005); null for any.</summary>
    public string? Form { get; init; }

    /// <summary>Only the items of batches whose origin is in this state, by its code, declared or unknown (<see cref="OriginDeclaration"/>); null for any.</summary>
    public string? Origin { get; init; }

    /// <summary>Only the items of batches this person submitted; null for any.</summary>
    public long? SubmittedBy { get; init; }

    /// <summary>Only the items whose annotation is this far; null for any. Only <see cref="ItemListing.CountedPageAsync"/> takes it.</summary>
    public CollectionAnnotation? Annotation { get; init; }

    /// <summary>How many items of the newest to leave out.</summary>
    public int Skip { get; init; }

    /// <summary>How many items the page holds.</summary>
    public int Take { get; init; } = 50;
}
