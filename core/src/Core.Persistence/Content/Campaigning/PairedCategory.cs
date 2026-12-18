namespace Core.Persistence.Content.Campaigning;

/// <summary>A category in the part of a campaign two people read.</summary>
/// <param name="Category">The identifier of the category in the version of the campaign.</param>
/// <param name="Items">How many items drawn for two people someone marked with it; zero when it was left out.</param>
public sealed record PairedCategory(string Category, int Items);
