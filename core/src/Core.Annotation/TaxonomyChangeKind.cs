using System.Text.Json.Serialization;

namespace Core.Annotation;

/// <summary>What became of a category since the version before, as the file declares it, in the words of whoever writes the taxonomy.</summary>
public enum TaxonomyChangeKind
{
    // The reader of the JSON takes a list of names for their sum: no two values sum to a third, and the coherence refuses the sum.

    /// <summary>The text changed and the meaning did not.</summary>
    [JsonStringEnumMemberName("esclarecida")]
    Clarified = 1,

    /// <summary>The category covers something else now.</summary>
    [JsonStringEnumMemberName("redefinida")]
    Redefined = 2,

    /// <summary>The category is gone.</summary>
    [JsonStringEnumMemberName("removida")]
    Removed = 4,

    /// <summary>What the category covered is now of more than one; the category itself may be gone or stay with less.</summary>
    [JsonStringEnumMemberName("dividida")]
    Split = 8,
}
