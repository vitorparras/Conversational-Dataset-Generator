namespace Core.Annotation;

/// <summary>The taxonomies the domains work under, kept from the start, when the check loaded them, until the host stops: a file changed later takes effect at the next start.</summary>
public sealed class TaxonomiesInForce
{
    private IReadOnlyDictionary<int, TaxonomyInForce> byDomain = new Dictionary<int, TaxonomyInForce>();

    /// <summary>The taxonomy of a domain; null for a domain the start did not load.</summary>
    /// <param name="domainId">The identifier of the domain.</param>
    public TaxonomyInForce? Of(int domainId) => byDomain.GetValueOrDefault(domainId);

    internal void Keep(IReadOnlyList<TaxonomyInForce> loaded) => byDomain = loaded.ToDictionary(taxonomy => taxonomy.Domain.Id);
}
