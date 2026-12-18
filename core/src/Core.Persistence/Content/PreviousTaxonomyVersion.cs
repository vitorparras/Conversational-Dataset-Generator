namespace Core.Persistence.Content;

/// <summary>The last version of the taxonomy recorded in a domain, which a version not recorded yet is compared with.</summary>
/// <param name="Version">The version.</param>
/// <param name="CategoryDigests">The digest of the text of each category; null when it was recorded before they were kept.</param>
/// <param name="Annotated">Whether the domain has an annotation, of any version.</param>
public sealed record PreviousTaxonomyVersion(string Version, string? CategoryDigests, bool Annotated);
