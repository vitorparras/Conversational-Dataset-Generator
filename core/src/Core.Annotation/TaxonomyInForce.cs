using System.Text.Json.Serialization;

namespace Core.Annotation;

/// <summary>The taxonomy a domain works under since the start, with where it came from: the file, by name, and the SHA-256 of its bytes.</summary>
/// <param name="Domain">The domain.</param>
/// <param name="File">The name of the file it was read from.</param>
/// <param name="Digest">The SHA-256 of the file, in lowercase hexadecimal.</param>
/// <param name="Taxonomy">The taxonomy.</param>
/// <param name="Document">The text of the file, whole, for the database to keep; no route answers it, since it has the examples withheld from the screens.</param>
public sealed record TaxonomyInForce(TaxonomyDomain Domain, string File, string Digest, Taxonomy Taxonomy, [property: JsonIgnore] string Document);
