namespace Core.Persistence.Content.Reporting;

/// <summary>The open reports of an item, with what their confirmation affects.</summary>
/// <param name="Reports">The open reports made on the text the item holds now, in the order of their spans.</param>
/// <param name="Annotations">How many annotations go stale when the text of the item changes.</param>
public sealed record OpenItemReports(IReadOnlyList<PersonalDataReport> Reports, long Annotations);
