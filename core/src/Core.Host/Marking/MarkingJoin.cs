using Core.Host.Screens;

namespace Core.Host.Marking;

/// <summary>What two pages of the same item marked, put together: what a page changed since it was shown goes over what stands, and what it did not change stays as it stands.</summary>
internal static class MarkingJoin
{
    /// <summary>What stands with the changes of a page put over it, the support aside, which the pieces shown decide.</summary>
    /// <param name="before">What the page showed as marked before.</param>
    /// <param name="sent">What the page marks now.</param>
    /// <param name="standing">What stands, of this page or of another.</param>
    internal static MarkingForm.Marked Of(MarkingForm.Marked before, MarkingForm.Marked sent, MarkingForm.Marked standing)
    {
        return new(
            [.. standing.Choices.Except(before.Choices.Except(sent.Choices)).Union(sent.Choices.Except(before.Choices))],
            Changed(marked => marked.Principal),
            standing.Axes.Keys.Union(sent.Axes.Keys)
                .Select(axis => (Axis: axis, Value: Changed(marked => marked.Axes.GetValueOrDefault(axis))))
                .Where(axis => axis.Value is not null)
                .ToDictionary(axis => axis.Axis, axis => axis.Value!, StringComparer.Ordinal))
        {
            Undecided = Changed(marked => marked.Undecided),
            Reason = Changed(marked => marked.Reason),
            Whole = Changed(marked => marked.Whole),
            Support = standing.Support,
        };

        T Changed<T>(Func<MarkingForm.Marked, T> of) => EqualityComparer<T>.Default.Equals(of(before), of(sent)) ? of(standing) : of(sent);
    }

    /// <summary>Whether two pages mark the same, the support aside.</summary>
    internal static bool Same(MarkingForm.Marked one, MarkingForm.Marked other) =>
        (one.Principal, one.Undecided, one.Reason, one.Whole) == (other.Principal, other.Undecided, other.Reason, other.Whole)
        && one.Choices.ToHashSet(StringComparer.Ordinal).SetEquals(other.Choices)
        && one.Axes.Count == other.Axes.Count
        && one.Axes.All(axis => other.Axes.GetValueOrDefault(axis.Key) == axis.Value);
}
