namespace Core.Persistence.Content.Writing;

/// <summary>
/// The texts of an item as they are when it is added: the raw text always, the others once the stage that makes them has run, and what was decided for each occurrence found when it was decided.
/// Only the host decides the occurrences, from the material the destinations were decided for, so that no caller records an item as clean without having analysed its text; an item added without
/// them holds none, and a reader finds nothing there.
/// </summary>
public sealed record NewItemText
{
    /// <summary>The texts of an item with the occurrences found in the raw text and the destination of each.</summary>
    /// <param name="raw">The text as it arrived; sealed on its way to the database.</param>
    /// <param name="pseudonymized">The pseudonymized text, sealed like the raw one; null while it does not exist.</param>
    /// <param name="occurrences">The occurrences with their destination, sealed with the item and never changed; an empty list is the decision that none was found.</param>
    public NewItemText(string raw, string? pseudonymized, IReadOnlyList<ItemOccurrence> occurrences)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(occurrences);
        Raw = raw;
        Pseudonymized = pseudonymized;
        Occurrences = occurrences;
    }

    /// <summary>The texts of an item whose occurrences were not decided, with what the item declares when its material was accommodated.</summary>
    /// <param name="raw">The text as it arrived; sealed on its way to the database.</param>
    /// <param name="pseudonymized">The pseudonymized text, sealed like the raw one; null while it does not exist.</param>
    /// <param name="accommodation">What the item declares when its material was accommodated into a form that is not exactly its own; null when it fits exactly and nothing was lost.</param>
    internal NewItemText(string raw, string? pseudonymized = null, ItemAccommodation? accommodation = null)
    {
        ArgumentNullException.ThrowIfNull(raw);
        Raw = raw;
        Pseudonymized = pseudonymized;
        Accommodation = accommodation;
    }

    /// <summary>The raw text of an item whose occurrences were not decided, with what the item declares when its material was accommodated.</summary>
    /// <param name="raw">The text as it arrived; sealed on its way to the database.</param>
    /// <param name="accommodation">What the item declares when its material was accommodated into a form that is not exactly its own; null when it fits exactly.</param>
    public NewItemText(string raw, ItemAccommodation? accommodation)
        : this(raw, null, accommodation)
    {
    }

    /// <summary>The text as it arrived; sealed on its way to the database.</summary>
    public string Raw { get; }

    /// <summary>The sanitized text, sealed like the raw one; null while it does not exist.</summary>
    public string? Sanitized => Sanitization?.Text;

    /// <summary>What the sanitization left with the item, the sanitized text among it; null while the item was not sanitized.</summary>
    public ItemSanitization? Sanitization { get; init; }

    /// <summary>The pseudonymized text, sealed like the raw one; null while it does not exist.</summary>
    public string? Pseudonymized { get; }

    /// <summary>The occurrences found in the raw text and the destination of each, sealed with the item and never changed; null when they were not decided.</summary>
    public IReadOnlyList<ItemOccurrence>? Occurrences { get; }

    /// <summary>The version of the model that answered the analysis of the item; null when it was not analysed or the answer gave none it can keep (issue 1117).</summary>
    public string? ModelVersion { get; init; }

    /// <summary>The version of the contract the analysis of the item was asked under; null when it was not analysed.</summary>
    public string? ContractVersion { get; init; }

    /// <summary>What the item declares when its material was accommodated into a form that is not exactly its own; null when it fits exactly and nothing was lost.</summary>
    public ItemAccommodation? Accommodation { get; init; }

    /// <summary>The entries of the map of the item, written with it and with its markers in one transaction; null when the item was not pseudonymized.</summary>
    public IReadOnlyList<NewMapEntry>? Map { get; init; }

    /// <summary>Where the item stands in its material, written with it and never changed; null when the material declared none.</summary>
    public ItemStructure? Structure { get; init; }
}
