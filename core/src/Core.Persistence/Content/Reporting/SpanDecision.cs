namespace Core.Persistence.Content.Reporting;

/// <summary>The decision on a span, which is the decision on every open report of it.</summary>
/// <param name="Reports">The open reports of the span the person saw.</param>
/// <param name="DrawMarker">Draws a marker of the kind that takes the place of the span; none when the reports are rejected.</param>
public sealed record SpanDecision(IReadOnlyList<long> Reports, Func<string>? DrawMarker);
