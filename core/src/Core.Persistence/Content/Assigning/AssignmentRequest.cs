namespace Core.Persistence.Content.Assigning;

/// <summary>An item to assign to a person, or to take from them, by the person who asks.</summary>
/// <param name="DomainId">The domain of the item, where who asks holds a grant.</param>
/// <param name="ItemId">The item.</param>
/// <param name="PersonId">The person who annotates it.</param>
/// <param name="ById">The person who asks.</param>
public sealed record AssignmentRequest(int DomainId, long ItemId, long PersonId, long ById);
