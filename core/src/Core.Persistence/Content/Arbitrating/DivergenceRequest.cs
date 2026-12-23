namespace Core.Persistence.Content.Arbitrating;

/// <summary>A page of the divergences asked for.</summary>
/// <param name="Page">The page, from one; taken to the nearest there is.</param>
/// <param name="Take">How many a page holds, at least one.</param>
public sealed record DivergenceRequest(int Page, int Take);
