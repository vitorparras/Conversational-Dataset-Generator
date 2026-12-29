namespace Core.Persistence.Content.Exporting;

/// <summary>The delivery of an export, as it was recorded; only who asked for it takes it.</summary>
/// <param name="Mark">The mark of the copy that left.</param>
/// <param name="DeliveredAt">When it was recorded, just before the file left.</param>
/// <param name="Content">The digest of the content.</param>
/// <param name="Archive">The digest of the whole archive.</param>
public sealed record ExportDeliveryStanding(string Mark, DateTimeOffset DeliveredAt, string Content, string Archive);
