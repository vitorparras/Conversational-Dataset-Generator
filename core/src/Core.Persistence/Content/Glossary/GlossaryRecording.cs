namespace Core.Persistence.Content.Glossary;

/// <summary>The answer to an entry of the glossary sent to be recorded.</summary>
/// <param name="Outcome">What became of it.</param>
public readonly record struct GlossaryRecording(GlossaryOutcome Outcome);
