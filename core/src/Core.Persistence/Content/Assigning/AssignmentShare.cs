namespace Core.Persistence.Content.Assigning;

/// <summary>What one code of a campaign has of its items.</summary>
/// <param name="Label">The code of the person in the campaign.</param>
/// <param name="Annotates">Whether the person still annotates in the domain.</param>
/// <param name="Items">How many items they have, already annotated or not, the ones they left included.</param>
/// <param name="Paired">How many of these were drawn for two people.</param>
/// <param name="Decided">How many of these they annotated.</param>
/// <param name="Left">How many they left without a reader.</param>
public sealed record AssignmentShare(string Label, bool Annotates, int Items, int Paired, int Decided, int Left);
