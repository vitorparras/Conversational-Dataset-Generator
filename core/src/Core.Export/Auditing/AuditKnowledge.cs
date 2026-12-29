using Core.Boundary.Contracts;

namespace Core.Export.Auditing;

/// <summary>What the audit is told besides the files. Nothing in it is ever written.</summary>
/// <param name="Names">The originals of the reversal map of the conversation, by each code that stands for it or for an item of it in the files; empty when it has none, since a code that is not here blocks.</param>
/// <param name="Suspected">What the language service found in each text it answered for; a text that is not here had no answer.</param>
/// <param name="Released">The stretches somebody released.</param>
public sealed record AuditKnowledge(
    IReadOnlyDictionary<string, IReadOnlyCollection<string>> Names, IReadOnlyDictionary<string, IReadOnlyList<Occurrence>> Suspected, IReadOnlyCollection<ReleasedStretch> Released)
{
    /// <summary>The models kept with the items of the set.</summary>
    public IReadOnlyCollection<string> Models { get; init; } = [];
}
