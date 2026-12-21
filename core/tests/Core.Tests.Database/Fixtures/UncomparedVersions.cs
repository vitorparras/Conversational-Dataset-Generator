using Core.Persistence.Content;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The recording of versions of the taxonomy for the tests that are not about the comparison between them, which finds nothing to refuse.</summary>
internal static class UncomparedVersions
{
    /// <summary>Records the versions given as the start does, with no defect found in any.</summary>
    public static Task<string?> RecordAsync(this TaxonomyVersions versions, IReadOnlyList<TaxonomyVersionRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versions);
        return versions.RecordAsync(rows, (_, _) => [], cancellationToken);
    }
}
