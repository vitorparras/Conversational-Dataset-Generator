namespace Core.Persistence.Content;

/// <summary>The statements of the versions of the taxonomy (issue 120): identifiers and digests, never a label or a definition.</summary>
public static partial class ContentQueries
{
    /// <summary>The digest of the version the domain declared already loaded under the same name; no row when the version is new.</summary>
    internal const string ReadTaxonomyVersionDigest = "SELECT digest FROM content.taxonomy_version WHERE domain_id = @domain AND version = @version";

    /// <summary>When the start first wrote the version of the domain declared, which is since when it is in force; no row when it never wrote it.</summary>
    internal const string ReadTaxonomyVersionLoadedAt = "SELECT loaded_at FROM content.taxonomy_version WHERE domain_id = @domain AND version = @version";

    /// <summary>Writes a version of the taxonomy of the domain declared; the row never changes.</summary>
    internal const string InsertTaxonomyVersion =
        "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, axis_values, undecided_reasons) "
        + "VALUES (@domain, @version, @digest, @categories, @axis_values, @undecided_reasons) ON CONFLICT DO NOTHING";

    /// <summary>Every row of the versions of the taxonomy of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyTaxonomyVersion = "SELECT pg_catalog.to_jsonb(t)::text FROM content.taxonomy_version t ORDER BY id";
}
