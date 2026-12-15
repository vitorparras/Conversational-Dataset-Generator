using Core.Annotation.Suggesting;

namespace Core.Annotation;

/// <summary>
/// Derives the provenance of a whole label from what the load served and what was submitted: the same categories with the same principal are accepted, a category in common is
/// corrected, and nothing in common, or nothing served, is created. A suggestion ignored entirely leaves nothing of it behind.
/// </summary>
public static class ProvenanceRule
{
    /// <summary>The provenance of the label.</summary>
    /// <param name="served">What the load of the form suggested; none when it suggested nothing.</param>
    /// <param name="submitted">The label judged against the version in force.</param>
    public static Provenance Of(Suggestion? served, AnnotationLabel submitted)
    {
        ArgumentNullException.ThrowIfNull(submitted);
        if (served is null || !served.Categories.Intersect(submitted.Categories, StringComparer.Ordinal).Any())
        {
            return Provenance.Created;
        }

        var same = served.Categories.ToHashSet(StringComparer.Ordinal).SetEquals(submitted.Categories)
            && string.Equals(served.Principal, submitted.Principal, StringComparison.Ordinal);
        return same ? Provenance.Accepted : Provenance.Corrected;
    }
}
