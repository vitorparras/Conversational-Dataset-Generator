namespace Core.Persistence.Content.Glossary;

/// <summary>An entry of the glossary named by another.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="WrittenAt">Since when it holds.</param>
public sealed record GlossaryReference(long Id, DateTimeOffset WrittenAt);
