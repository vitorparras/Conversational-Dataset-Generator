namespace Core.Persistence.Domains;

/// <summary>
/// A domain as the list shows it. The database reads no version of the taxonomy or of the dimensions, which the start loads from the file of each domain: the list leaves both
/// absent (null), never a made-up value, and whoever shows it fills them in from what the start loaded.
/// </summary>
/// <param name="Id">The identifier of the domain.</param>
/// <param name="Name">The name of the domain.</param>
/// <param name="CreatedAt">When the domain was created.</param>
/// <param name="TaxonomyVersion">The version of the taxonomy loaded for the domain; null when none was loaded.</param>
/// <param name="DimensionsVersion">The version of the dimensions loaded for the domain, declared in the same file; null when none was loaded.</param>
public sealed record ListedDomain(int Id, string Name, DateTimeOffset CreatedAt, string? TaxonomyVersion, string? DimensionsVersion);
