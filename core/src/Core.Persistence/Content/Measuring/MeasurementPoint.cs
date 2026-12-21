namespace Core.Persistence.Content.Measuring;

/// <summary>A point of the base that keeps two measurements from being compared when they differ in it.</summary>
public enum MeasurementPoint
{
    /// <summary>The version of the taxonomy of the domain.</summary>
    Taxonomy,

    /// <summary>The unit of analysis.</summary>
    Unit,

    /// <summary>How the occurrences of the same message count.</summary>
    Replicated,

    /// <summary>The credit of the partial agreement.</summary>
    Credit,

    /// <summary>The distance between values.</summary>
    Distance,

    /// <summary>Whether the people were shown a suggestion.</summary>
    Suggestion,

    /// <summary>The rounding of the results.</summary>
    Rounding,
}
