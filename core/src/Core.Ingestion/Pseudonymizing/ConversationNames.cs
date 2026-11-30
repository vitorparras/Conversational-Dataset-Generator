namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// What the other messages of a conversation give the names new to an item rerun (issue 958): the marker another message holds for the same person, by the original and kind of the
/// name, and the group the service gave each name that takes a new marker, so that two spellings of one group take one.
/// </summary>
/// <param name="Shared">The marker of another message for each name, by its original and kind.</param>
/// <param name="NewGroups">The group of each name that takes a new marker, by its original and kind.</param>
public sealed record ConversationNames(IReadOnlyDictionary<OriginalOfKind, string> Shared, IReadOnlyDictionary<OriginalOfKind, int> NewGroups)
{
    /// <summary>Nothing given: every name new to the item takes a marker of its own.</summary>
    public static ConversationNames None { get; } = new(new Dictionary<OriginalOfKind, string>(), new Dictionary<OriginalOfKind, int>());

    /// <summary>How many names are shared and how many are new; never a name.</summary>
    public override string ToString() => $"ConversationNames {{ Shared = {Shared.Count}, NewGroups = {NewGroups.Count} }}";
}
