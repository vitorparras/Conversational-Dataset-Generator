namespace Core.Host.Releasing;

/// <summary>What stops the export, as the screen says it.</summary>
/// <param name="Name">What stops it.</param>
/// <param name="Detail">How much of it there is, or what to do.</param>
/// <param name="Where">Where it is mended.</param>
/// <param name="Href">The address of that place; none when it is no screen of who curates.</param>
internal sealed record ReleaseObstacle(string Name, string Detail, string Where, string? Href = null);
