namespace Core.Ingestion.Sanitizing;

/// <summary>The text of each marker. Every marker is ASCII, so its length in UTF-16 units is its length in code points.</summary>
internal static class SanitizationMarkers
{
    /// <summary>The bracketed type written in place of the removed span.</summary>
    internal static string Text(SanitizationMarker marker) => marker switch
    {
        SanitizationMarker.Data => "[dado]",
        SanitizationMarker.Document => "[documento]",
        SanitizationMarker.Contact => "[contato]",
        SanitizationMarker.Date => "[data]",
        _ => throw new ArgumentOutOfRangeException(nameof(marker), marker, "The marker is not known."),
    };

    /// <summary>How many code points the marker the code points given start with takes; zero when they start with none.</summary>
    internal static int WidthAtStart(ReadOnlySpan<string> points)
    {
        if (points[0] != "[")
        {
            return 0;
        }

        var opening = string.Concat(points[..Math.Min(points.Length, Width(SanitizationMarker.Document))]);
        return Enum.GetValues<SanitizationMarker>().Where(marker => opening.StartsWith(Text(marker), StringComparison.Ordinal)).Select(Width).FirstOrDefault();
    }

    /// <summary>How many code points the marker takes in the sanitized text.</summary>
    internal static int Width(SanitizationMarker marker) => Text(marker).Length;
}
