namespace Core.Persistence.Content.Opinions;

/// <summary>An opinion as it was kept.</summary>
/// <param name="Text">What was checked, the answers and the counts.</param>
/// <param name="SetDigest">The digest of the set it is about.</param>
/// <param name="IssuedAt">When it was given.</param>
public sealed record KeptOpinion(string Text, string SetDigest, DateTimeOffset IssuedAt);
