namespace Core.Persistence.Content.Assigning;

/// <summary>A code somebody asks the name of.</summary>
/// <param name="Campaign">The campaign, open or closed.</param>
/// <param name="Label">The code.</param>
/// <param name="Seen">How many times the person had looked it up when the page was opened.</param>
public sealed record LabelAsked(long Campaign, string Label, long Seen);
