namespace Core.Persistence.Content.Exporting;

/// <summary>What a request was last stopped by, as one person sees it.</summary>
/// <param name="Found">The findings, in the order they were kept.</param>
/// <param name="MayRelease">Whether the person approved the request and the approval still holds.</param>
public sealed record KeptFindings(IReadOnlyList<KeptFinding> Found, bool MayRelease);
