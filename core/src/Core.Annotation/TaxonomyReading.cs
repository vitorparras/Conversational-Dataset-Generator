namespace Core.Annotation;

/// <summary>What the reading of one file concluded: the taxonomy, or every defect found, each named; never both.</summary>
public sealed record TaxonomyReading
{
    private TaxonomyReading(Taxonomy? taxonomy, IReadOnlyList<string> defects)
    {
        Taxonomy = taxonomy;
        Defects = defects;
    }

    /// <summary>The taxonomy; null when the file has a defect.</summary>
    public Taxonomy? Taxonomy { get; }

    /// <summary>The defects, as whoever operates reads them; empty when the file was read.</summary>
    public IReadOnlyList<string> Defects { get; }

    internal static TaxonomyReading Read(Taxonomy taxonomy) => new(taxonomy, []);

    internal static TaxonomyReading Refused(IReadOnlyList<string> defects) => new(null, defects);
}
