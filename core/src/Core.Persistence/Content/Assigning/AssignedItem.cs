namespace Core.Persistence.Content.Assigning;

/// <summary>An item a person still has to annotate. Nothing here tells whether another person has it too.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Form">The form it holds (the one it was accommodated into, or else the one its batch declared); null when the batch declared none.</param>
/// <param name="AssignedAt">When it was assigned to the person.</param>
/// <param name="Drafted">Whether a draft of the person stands on it; a draft is no annotation, so the item is still to annotate.</param>
public sealed record AssignedItem(long ItemId, string? Form, DateTimeOffset AssignedAt, bool Drafted);
