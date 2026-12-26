namespace Core.Persistence.Content;

/// <summary>The statements of the versions of the taxonomy (issue 120): identifiers and digests, with the file each version came from.</summary>
public static partial class ContentQueries
{
    /// <summary>The digest of the version the domain declared already loaded under the same name, and whether it has the digests of its categories and its file; no row when the version is new.</summary>
    internal const string ReadTaxonomyVersionDigest = "SELECT digest, category_digests IS NOT NULL, document IS NOT NULL FROM content.taxonomy_version WHERE domain_id = @domain AND version = @version";

    /// <summary>When the start first wrote the version of the domain declared, which is since when it is in force; no row when it never wrote it.</summary>
    internal const string ReadTaxonomyVersionLoadedAt = "SELECT loaded_at FROM content.taxonomy_version WHERE domain_id = @domain AND version = @version";

    /// <summary>
    /// Holds the versions recorded in the domain declared until the transaction ends, unless the version given is recorded already: every annotation and every campaign names one of them,
    /// so the ones being written are waited for and no other is written meanwhile.
    /// </summary>
    internal const string ReadTaxonomyVersionsToHold =
        "SELECT t.id FROM content.taxonomy_version t WHERE t.domain_id = @domain "
        + "AND NOT EXISTS (SELECT 1 FROM content.taxonomy_version w WHERE w.domain_id = @domain AND w.version = @version) ORDER BY t.id FOR UPDATE OF t";

    /// <summary>The versions recorded in the domain declared, the last first, and whether the domain has an annotation; no row when the version given is recorded already, or none is.</summary>
    internal const string ReadTaxonomyVersionsBefore =
        "SELECT t.version, t.category_digests, EXISTS (SELECT 1 FROM content.annotation a WHERE a.domain_id = @domain) FROM content.taxonomy_version t "
        + "WHERE t.domain_id = @domain AND NOT EXISTS (SELECT 1 FROM content.taxonomy_version w WHERE w.domain_id = @domain AND w.version = @version) ORDER BY t.id DESC";

    /// <summary>Gives to the version recorded without the digests of the categories or without its file what it lacks, from the file the digest proves to be its own; the one change a version takes.</summary>
    internal const string CloseTaxonomyVersion =
        "UPDATE content.taxonomy_version SET category_digests = coalesce(category_digests, @category_digests), document = coalesce(document, @document) "
        + "WHERE domain_id = @domain AND version = @version AND digest = @digest AND (category_digests IS NULL OR document IS NULL)";

    /// <summary>Writes a version of the taxonomy of the domain declared; the row never changes, but for the digests and the file one recorded before them takes once.</summary>
    internal const string InsertTaxonomyVersion =
        "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, axis_values, undecided_reasons, category_digests, declared_changes, document) "
        + "VALUES (@domain, @version, @digest, @categories, @axis_values, @undecided_reasons, @category_digests, @declared_changes, @document) ON CONFLICT DO NOTHING";

    /// <summary>Every row of the versions of the taxonomy of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyTaxonomyVersion = "SELECT pg_catalog.to_jsonb(t)::text FROM content.taxonomy_version t ORDER BY id";
}
