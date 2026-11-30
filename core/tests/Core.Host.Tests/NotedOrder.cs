using System.Collections.Concurrent;
using Core.Boundary.Text;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;

namespace Core.Host.Tests;

/// <summary>
/// The order in which the sanitization and the swap run (criterion 5 of the phase, issue 952): the first step of the steps in force and the draw of the swap each note when they run,
/// so that a test reads that each swap comes after the sanitization of the text it swaps, and never before it.
/// </summary>
internal sealed class NotedOrder
{
    internal const string Sanitized = "sanitizado";

    internal const string Swapped = "trocado";

    private readonly ConcurrentQueue<string> noted = new();

    /// <summary>What ran, in the order it ran.</summary>
    internal IReadOnlyList<string> Noted => [.. noted];

    /// <summary>The steps in force, the same names and versions, whose first step notes each text it is given.</summary>
    internal SanitizationSteps Steps()
    {
        var steps = CompositionRoot.StepsOf().Steps;
        return new([new Noting(steps[0], noted), .. steps.Skip(1)]);
    }

    /// <summary>The swap of the composition, with a draw that notes each time the swap draws.</summary>
    internal PseudonymSwap Swap() => new(new TextBoundaries(), (elsewhere, known) =>
    {
        noted.Enqueue(Swapped);
        return new ConversationMarkers(new MarkerDraw(), elsewhere, known);
    });

    /// <summary>Asserts that the sanitization ran first, that a swap ran, and that each swap came right after a sanitization.</summary>
    internal void AssertEachSwapFollowsTheSanitization()
    {
        var order = Noted;
        Assert.Equal(Sanitized, order[0]);
        Assert.Contains(Swapped, order);
        Assert.All(Enumerable.Range(1, order.Count - 1).Where(at => order[at] == Swapped), at => Assert.Equal(Sanitized, order[at - 1]));
    }

    /// <summary>A step that notes the text it is given and then does what the step it holds does.</summary>
    private sealed class Noting(ISanitizationStep step, ConcurrentQueue<string> noted) : ISanitizationStep
    {
        public string Name => step.Name;

        public int Version => step.Version;

        public StepScope? Scope => step.Scope;

        public IReadOnlyList<SanitizationEdit> Edits(StepInput input)
        {
            noted.Enqueue(Sanitized);
            return step.Edits(input);
        }

        public int Untreated(StepInput input) => step.Untreated(input);
    }
}
