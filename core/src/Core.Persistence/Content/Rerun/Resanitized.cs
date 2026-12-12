using Core.Persistence.Content.Writing;

namespace Core.Persistence.Content.Rerun;

/// <summary>What the rerun of an item produced, and whether the text is, ordinal, the one it holds; the text and the trail are sealed on their way.</summary>
/// <param name="Text">The sanitized text.</param>
/// <param name="Version">The version of the steps that produced it.</param>
/// <param name="Steps">The steps, one name@version per line.</param>
/// <param name="Trail">The trail back to the raw text.</param>
/// <param name="Counts">The edits of each step, in order.</param>
/// <param name="Untreated">What each step left untreated, in order.</param>
/// <param name="Identical">Whether the text is the one the item holds.</param>
public sealed record Resanitized(string Text, string Version, string Steps, string Trail, IReadOnlyList<int> Counts, IReadOnlyList<int> Untreated, bool Identical)
{
    /// <summary>The text the swap made of the new sanitized one; null when the rerun does not pseudonymize the item.</summary>
    public string? Pseudonymized { get; init; }

    /// <summary>
    /// The entries of the new map of the item, the markers it held already among them, drawn again for none; null when the rerun does not pseudonymize. The markers the text no longer
    /// holds leave the item and stay held in the installation.
    /// </summary>
    public IReadOnlyList<NewMapEntry>? Map { get; init; }

    /// <summary>
    /// The markers of the new map that another message of the conversation holds and the item takes for the same person (issue 958): its batch holds them already, and they are not
    /// drawn; null when the item takes none.
    /// </summary>
    public IReadOnlySet<string>? Shared { get; init; }

    /// <summary>The version of the model that answered the new analysis the rerun asked; null when it asked none or the answer gave none the row can keep.</summary>
    public string? ModelVersion { get; init; }

    /// <summary>The version of the contract the new analysis was asked under; null when the rerun asked no new analysis.</summary>
    public string? ContractVersion { get; init; }

    /// <summary>The version, the counts and whether it is identical; never the text nor the trail.</summary>
    public override string ToString() => $"Resanitized {{ Version = {Version}, Counts = {string.Join(", ", Counts)}, Identical = {Identical} }}";
}
