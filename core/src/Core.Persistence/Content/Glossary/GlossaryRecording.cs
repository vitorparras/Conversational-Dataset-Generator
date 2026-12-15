namespace Core.Persistence.Content.Glossary;

/// <summary>The answer to an entry of the glossary sent to be recorded.</summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Unopened">How many items could not be opened to look for the example, only for <see cref="GlossaryOutcome.MaterialNotOpened" />.</param>
public sealed record GlossaryRecording(GlossaryOutcome Outcome, int Unopened = 0);
