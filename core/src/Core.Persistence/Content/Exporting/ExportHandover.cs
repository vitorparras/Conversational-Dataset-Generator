namespace Core.Persistence.Content.Exporting;

/// <summary>A delivery already made of the file of an export.</summary>
/// <param name="Mark">The mark the manifest of the file carries.</param>
/// <param name="At">When it was taken.</param>
/// <param name="Archive">The digest of the file.</param>
public sealed record ExportHandover(string Mark, DateTimeOffset At, string Archive);
