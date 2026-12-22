namespace Core.Persistence.Content.Glossary;

/// <summary>A version of the taxonomy recorded before that comes back into use, after another one was in use in the domain.</summary>
/// <param name="VersionId">The row of the version.</param>
/// <param name="LastItem">The last item the domain has; zero when it has none.</param>
/// <param name="MaterialCameIn">Whether material came in since the examples of the version were last looked for.</param>
public sealed record VersionBackInUse(long VersionId, long LastItem, bool MaterialCameIn);
