namespace Core.Persistence.Content.Assigning;

/// <summary>A draw that gave items of a campaign.</summary>
/// <param name="Seed">The seed, in lowercase hexadecimal.</param>
/// <param name="At">When it was made.</param>
public sealed record AssignmentDraw(string Seed, DateTimeOffset At);
