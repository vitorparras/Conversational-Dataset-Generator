namespace Core.Persistence.Content.Exporting;

/// <summary>The digests of what a production of an export made.</summary>
/// <param name="Selection">The digest of the set, selected again as the production closes.</param>
/// <param name="Content">The digest of the content.</param>
public sealed record ExportRunDigests(string Selection, string Content);
