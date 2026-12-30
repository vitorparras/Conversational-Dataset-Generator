using System.Text;
using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Runs the declared steps over a text whose occurrences were decided, in their order, each over the text the step before it left, and records the version of the list in what it
/// returns (decision 0015). A step returns edits and never the text; the sanitizer applies them, writing the typed marker in the place of what was removed, a removal reaching
/// over the whole of an occurrence it touches and of the electronic address that occurrence is in, and carries every occurrence to the positions of the new text, over what a step
/// wrote in it, so that the pseudonymized can be resolved and reversed through the trail (decision 0012). A material whose destinations were not decided is refused, since nothing then says what may stay.
/// </summary>
public sealed class Sanitizer
{
    private readonly SanitizationSteps steps;
    private readonly ITextBoundaries boundaries;

    /// <summary>The sanitizer of the declared steps, which counts and cuts the text by code points.</summary>
    /// <param name="steps">The steps in their order, with the version of the list.</param>
    /// <param name="boundaries">Counts and cuts the text by code points.</param>
    public Sanitizer(SanitizationSteps steps, ITextBoundaries boundaries)
    {
        this.steps = steps ?? throw new ArgumentNullException(nameof(steps));
        this.boundaries = boundaries ?? throw new ArgumentNullException(nameof(boundaries));
    }

    /// <summary>The sanitized text, its trail and the report of each step, or the refusal when no destination was decided.</summary>
    /// <param name="raw">The text as it came, whose positions count code points.</param>
    /// <param name="decided">Every occurrence found in the text, with its destination; null when the destinations were not decided.</param>
    /// <exception cref="ArgumentException">An occurrence falls outside the text.</exception>
    /// <exception cref="SanitizationStepFailedException">A step failed, or returned edits that do not fit the text it received; a cancellation passes as it came.</exception>
    public SanitizationResult Sanitize(string raw, IReadOnlyList<DecidedOccurrence>? decided)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (decided is null)
        {
            return SanitizationResult.Refused(SanitizationRefusal.Undecided);
        }

        var rawLength = boundaries.CodePointCount(raw);
        var occurrences = Checked(decided, rawLength).ConvertAll(occurrence => new Carry(occurrence, occurrence.Occurrence));
        var text = raw;
        var length = rawLength;
        var trail = new List<TrailStep>(steps.Steps.Count);
        var report = new List<StepReport>(steps.Steps.Count);
        foreach (var step in steps.Steps)
        {
            var (applied, untreated) = Run(step, new StepInput(text, occurrences.ConvertAll(carry => carry.Now)), length);
            text = Apply(text, applied);
            occurrences = Carried(occurrences, applied);
            length = applied.OutputLength;
            trail.Add(applied);
            report.Add(new StepReport(step.Name, step.Version, applied.Edits) { Untreated = untreated });
        }

        return SanitizationResult.Of(new SanitizedText
        {
            Text = text,
            Version = steps.Version,
            Order = steps.Order,
            Trail = new SanitizationTrail(rawLength, trail),
            Report = report,
            Pseudonyms = [.. occurrences.Where(Pseudonymized).Select(carry => carry.Now)],
            Sources = [.. occurrences.Where(Pseudonymized).Select(carry => carry.Raw)],
        });
    }

    /// <summary>The version of the list of steps every text sanitized here carries.</summary>
    public string Version => steps.Version;

    private (TrailStep Applied, int Untreated) Run(ISanitizationStep step, StepInput input, int length)
    {
        try
        {
            var edits = step.Edits(input);
            if (edits.Any(edit => edit?.Replacement is { } written && boundaries.CodePointCount(written) != edit.ReplacementWidth))
            {
                throw new ArgumentException("An edit does not take the code points it says it takes.", nameof(step));
            }

            var given = TrailStep.Of(length, edits);
            return (TrailStep.Of(length, WholeRemovals.Widened(given.Edits, input.Occurrences, () => IdentifierPoints.Of(boundaries.CodePoints(input.Text)))), step.Untreated(input));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            throw SanitizationStepFailedException.Of(step.Name, failure);
        }
    }

    private static List<DecidedOccurrence> Checked(IReadOnlyList<DecidedOccurrence> decided, int length)
    {
        foreach (var occurrence in decided)
        {
            var span = occurrence?.Occurrence ?? throw new ArgumentException("An occurrence is missing.", nameof(decided));
            if (span.Start < 0 || span.End < span.Start || span.End > length)
            {
                throw new ArgumentException("An occurrence falls outside the text.", nameof(decided));
            }
        }

        return [.. decided];
    }

    private static bool Pseudonymized(Carry carry) => carry.Now.Destination == Destination.Pseudonymize;

    /// <summary>
    /// The occurrences in the text the step left: one no edit touches moves; one a removal touches left with it, whole; one to remove or to pseudonymize that only rewrites touch goes on
    /// over what they wrote, and leaves only when nothing of it is left; a preserved one that an edit touches leaves.
    /// </summary>
    private static List<Carry> Carried(IEnumerable<Carry> occurrences, TrailStep step)
    {
        var carried = new List<Carry>();
        foreach (var (decided, raw) in occurrences)
        {
            var (start, end) = (decided.Occurrence.Start, decided.Occurrence.End);
            var span = step.Forward(start, end);
            if (!span.Exists && decided.Destination != Destination.Preserve && !step.Removes(start, end))
            {
                span = step.Cover(start, end);
            }

            if (span.Exists)
            {
                carried.Add(new Carry(decided with { Occurrence = decided.Occurrence with { Start = span.Start, End = span.End } }, raw));
            }
        }

        return carried;
    }

    private string Apply(string text, TrailStep step)
    {
        var builder = new StringBuilder(text.Length);
        var at = 0;
        foreach (var edit in step.Edits)
        {
            _ = builder.Append(boundaries.Span(text, at, edit.Start)).Append(edit.Written);
            at = edit.End;
        }

        return builder.Append(boundaries.Span(text, at, step.InputLength)).ToString();
    }

    /// <summary>An occurrence where it now lies, and where it lay in the raw text.</summary>
    private readonly record struct Carry(DecidedOccurrence Now, Occurrence Raw);
}
