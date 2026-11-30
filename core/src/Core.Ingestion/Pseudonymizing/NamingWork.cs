using Core.Boundary.Contracts;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>The rerun of the steps in force and the swap, what asks the service for texts and what opens the other messages of the conversation (issue 958).</summary>
/// <param name="Steps">The rerun of the steps in force.</param>
/// <param name="Swap">Slices the originals.</param>
/// <param name="Ask">The answer of the service for the texts given, each with its author; none when it did not answer.</param>
/// <param name="Reading">The items of the conversation and what opens them.</param>
public sealed record NamingWork(
    SanitizationRerun Steps, PseudonymSwap Swap, Func<IReadOnlyList<ItemText>, CancellationToken, Task<ItemAnalysisResponse?>> Ask, MessageReading Reading);
