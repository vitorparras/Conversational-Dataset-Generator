namespace Core.Persistence.Content.Campaigning;

/// <summary>An item drawn for a person, with what keeps it from coming back to them.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="ReadBefore">Whether the person had read it before the campaign, in another or in a trial.</param>
/// <param name="Replicated">Whether a message of it appears in another item too.</param>
public sealed record ReturnCandidate(long ItemId, bool ReadBefore, bool Replicated);
