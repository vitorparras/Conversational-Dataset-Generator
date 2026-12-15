namespace Core.Persistence.Content.Assigning;

/// <summary>An item a person still has to annotate. Nothing here tells whether another person has it too.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Form">The form the material was accommodated into; null when the batch declared none.</param>
/// <param name="AssignedAt">When it was assigned to the person.</param>
public sealed record AssignedItem(long ItemId, string? Form, DateTimeOffset AssignedAt);
