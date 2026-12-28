namespace Core.Persistence.Content.Exporting;

/// <summary>The digests of what a production of an export made.</summary>
/// <param name="Selection">The digest of the set by what is recorded as the production closes; none when it no longer leaves.</param>
/// <param name="Content">The digest of the content.</param>
public sealed record ExportRunDigests(Func<ExportFacts, string?> Selection, string Content);
