namespace Core.Persistence.Content.Exporting;

/// <summary>A version of the taxonomy as it is kept.</summary>
/// <param name="Name">The version.</param>
/// <param name="Categories">The digest of the text of each category, in the order of the version; none for one recorded before they were kept.</param>
/// <param name="AxisValues">The values of its axes, each as axis and value.</param>
public sealed record ExportedVersion(string Name, IReadOnlyList<KeyValuePair<string, string?>> Categories, IReadOnlyList<string> AxisValues)
{
    /// <summary>Whether its whole text is kept.</summary>
    public required bool HasText { get; init; }
}
