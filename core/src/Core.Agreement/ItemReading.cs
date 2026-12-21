using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace Core.Agreement;

/// <summary>What one person said of one item, in codes.</summary>
/// <param name="Item">The number of the item; none when the annotation is of the whole material.</param>
/// <param name="Person">The code of the person.</param>
/// <param name="Categories">The categories, in any order; none when undecided.</param>
/// <param name="Principal">The principal category; none when undecided.</param>
/// <param name="PrincipalDerived">Whether the tie derived the principal, instead of the person choosing it.</param>
/// <param name="FirstOccurrence">The number of the item where the same message first appears; none when it is not replicated.</param>
public sealed record ItemReading(long? Item, string Person, IReadOnlyList<string> Categories, string? Principal, bool PrincipalDerived, long? FirstOccurrence)
{
    /// <summary>The value given along each dimension, both in codes; the dimension with no value is absent.</summary>
    public IReadOnlyDictionary<string, string> Dimensions { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>The stretch marked; none when the annotation is of the whole item.</summary>
    public ReadingSpan? Span { get; init; }

    /// <summary>How the categories relate to the suggestion the person was shown.</summary>
    public ReadingProvenance Provenance { get; init; }

    /// <summary>Whether the person had already read the item in the campaign: never weighed against another person, only against their own first reading.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SecondPass { get; init; }
}
