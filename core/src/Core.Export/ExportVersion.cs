namespace Core.Export;

/// <summary>A version of the taxonomy some reading of the campaign was made under.</summary>
/// <param name="Name">The version.</param>
/// <param name="Categories">The digest of the text of each of its categories, in its order; none for one recorded before they were kept.</param>
/// <param name="AxisValues">The values of its axes, each as axis and value.</param>
public sealed record ExportVersion(string Name, IReadOnlyList<KeyValuePair<string, string?>> Categories, IReadOnlyList<string> AxisValues)
{
    /// <summary>Whether its whole text is kept, which the file carries; one recorded before the texts were kept has none until its file comes back.</summary>
    public required bool HasText { get; init; }
}
