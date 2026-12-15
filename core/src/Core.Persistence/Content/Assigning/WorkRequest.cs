namespace Core.Persistence.Content.Assigning;

/// <summary>Which of the items a person still has to annotate to show.</summary>
/// <param name="Drafted">Only the items with a draft, or only those without; null for both.</param>
/// <param name="Page">The page asked, from one.</param>
/// <param name="Take">How many items a page holds.</param>
public sealed record WorkRequest(bool? Drafted, int Page, int Take);
