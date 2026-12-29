namespace Core.Persistence.Content.Exporting;

/// <summary>What is handed over to who asked for an export, made just before it leaves.</summary>
/// <param name="Selection">The digest and the condition of the set, from what is recorded at the moment of the delivery; none when something stops it.</param>
/// <param name="Mark">The mark drawn for this delivery.</param>
/// <param name="Content">The digest of the content, as the last production kept it.</param>
/// <param name="Archive">The digest of the whole archive that leaves.</param>
public sealed record ExportDelivery(Func<ExportFacts, (string Digest, string Condition)?> Selection, string Mark, string Content, string Archive);
