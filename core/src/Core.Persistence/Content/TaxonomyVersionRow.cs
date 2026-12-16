namespace Core.Persistence.Content;

/// <summary>A version of the taxonomy of a domain as the table keeps it: identifiers, one per line, and no label or definition.</summary>
/// <param name="DomainId">The identifier of the domain.</param>
/// <param name="DomainName">The name of the domain, which a refusal says and the table does not keep.</param>
/// <param name="Version">The version the file declares.</param>
/// <param name="Digest">The SHA-256 of the file, in lowercase hexadecimal.</param>
/// <param name="Categories">The identifiers of the categories in the order of the file, each after its parent and a slash when it has one.</param>
/// <param name="AxisValues">The values of the axes as axis/value; null when the domain has no axis.</param>
/// <param name="UndecidedReasons">The reasons for not deciding.</param>
public sealed record TaxonomyVersionRow(
    int DomainId, string DomainName, string Version, string Digest, string Categories, string? AxisValues, string UndecidedReasons);
