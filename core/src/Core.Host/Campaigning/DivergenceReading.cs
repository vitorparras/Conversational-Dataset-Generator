using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Campaigning;

/// <summary>Compares the two readings the database keeps by the rule of the agreement, which knows nothing of the database.</summary>
internal static class DivergenceReading
{
    /// <inheritdoc cref="DivergenceComparison" />
    internal static IReadOnlyList<string> Compare(AnnotationReading first, AnnotationReading second, bool categories, bool principal, bool axes) =>
        DivergenceRule.Of(Of(first), Of(second), categories, principal, axes);

    private static ItemReading Of(AnnotationReading reading) =>
        new(Item: null, reading.AuthorId.ToString(CultureInfo.InvariantCulture), reading.Categories, reading.Principal, reading.PrincipalDerived, FirstOccurrence: null) { Dimensions = reading.Axes };
}
