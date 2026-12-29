namespace Core.Persistence.Content.Exporting;

/// <summary>The set of a delivery, as it is recorded at the moment of it.</summary>
/// <param name="Digest">The digest of the set.</param>
/// <param name="Condition">The condition of use the set leaves under.</param>
public sealed record ExportDeliverySet(string Digest, string Condition);
