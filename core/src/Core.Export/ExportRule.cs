using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Core.Export;

/// <summary>
/// Says what leaves of a campaign and everything that stops it at once: the synthetic set, which is of the program and not of the campaign, the opinion and the items that wait, the reports and the texts held, the labels, the limits, the condition and the shift of the dates.
/// While an item waits, nothing is selected: the condition and the limits would be told of a set that still changes, and the selection has no digest.
/// </summary>
public static class ExportRule
{
    /// <summary>The form of the file the set would leave in, which is part of the digest.</summary>
    public const string Schema = "cdg-dataset/1";

    /// <summary>What would leave, what stays out and what stops it.</summary>
    /// <param name="standing">What is recorded of the campaign.</param>
    /// <param name="request">What is asked.</param>
    /// <param name="conditions">The conditions the installation knows, the strictest first; the one asked must be among them.</param>
    /// <param name="floors">The limits the domain declares.</param>
    public static ExportSelection Of(ExportStanding standing, ExportRequest request, IReadOnlyList<string> conditions, ExportFloors floors)
    {
        ArgumentNullException.ThrowIfNull(standing);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(floors);
        if (!conditions.Contains(request.Condition, StringComparer.Ordinal))
        {
            throw new ArgumentException("A condition the installation does not know.", nameof(request));
        }

        var selection = standing.Pending.Count == 0 ? Selected(standing, request, conditions, floors) : new ExportSelection { Version = standing.Version };
        return selection with
        {
            Refusals =
            [
                .. OfCases(standing), .. OfOpinion(standing), .. OfPrivacy(standing), .. OfLabels(standing), .. OfUndeclared(floors), .. selection.Refusals, .. OfShift(standing.Shift)
            ]
        };
    }

    private static IReadOnlyList<ExportRefusal> OfShift(ShiftStanding shift) => shift switch
    {
        ShiftStanding.Kept => [],
        ShiftStanding.Lost => [new ExportRefusal(ExportRefusalKind.ShiftLost)],
        ShiftStanding.Unread => [new ExportRefusal(ExportRefusalKind.ShiftUnread)],
        _ => [new ExportRefusal(ExportRefusalKind.ShiftNotDrawn)],
    };

    private static IEnumerable<ExportRefusal> OfCases(ExportStanding standing) =>
        standing.StepsWithoutACase.Count == 0 ? [] : [new ExportRefusal(ExportRefusalKind.StepWithoutACase) { Names = standing.StepsWithoutACase }];

    // An item that waits refuses by itself, whatever the opinion says, or the set would be left unmeasured with nothing against it.
    private static IEnumerable<ExportRefusal> OfOpinion(ExportStanding standing)
    {
        if (standing.Opinion is OpinionStanding.None or OpinionStanding.Outdated)
        {
            yield return new ExportRefusal(standing.Opinion is OpinionStanding.None ? ExportRefusalKind.WithoutOpinion : ExportRefusalKind.OutdatedOpinion);
        }

        if (standing.Opinion is OpinionStanding.NotReady || standing.Pending.Count > 0)
        {
            yield return new ExportRefusal(ExportRefusalKind.NotReady) { Details = [.. standing.Pending.Order(StringComparer.Ordinal)], Measured = standing.Pending.Count };
        }
    }

    private static IEnumerable<ExportRefusal> OfPrivacy(ExportStanding standing) =>
        new[] { new ExportRefusal(ExportRefusalKind.OpenReport) { Measured = standing.OpenReports }, new ExportRefusal(ExportRefusalKind.HeldText) { Measured = standing.HeldTexts } }
            .Where(refusal => refusal.Measured > 0);

    // The items left out are held to the version too: their readings leave apart, without the text.
    private static IEnumerable<ExportRefusal> OfLabels(ExportStanding standing)
    {
        if (standing.Versions.Count > 1)
        {
            yield return new ExportRefusal(ExportRefusalKind.MixedVersions)
            {
                Names = [.. standing.Versions.Select(version => version.Name).Order(StringComparer.Ordinal)],
                Details = Redefined(standing.Versions),
            };
        }

        var version = VersionOf(standing);
        if (!version.HasText)
        {
            yield return new ExportRefusal(ExportRefusalKind.VersionWithoutText) { Names = [version.Name] };
        }

        var known = version.Categories.Select(category => category.Key).Concat(version.AxisValues).ToHashSet(StringComparer.Ordinal);
        foreach (var foreign in standing.Items.SelectMany(item => item.Labels.Where(label => !known.Contains(label)).Select(label => (Label: label, item.Code)))
            .GroupBy(found => found.Label, found => found.Code, StringComparer.Ordinal).OrderBy(found => found.Key, StringComparer.Ordinal))
        {
            var items = foreign.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            yield return new ExportRefusal(ExportRefusalKind.ForeignLabel) { Names = [foreign.Key], Details = items, Measured = items.Length };
        }
    }

    // A category with no digest cannot be shown to be the same, so it counts as redefined.
    private static string[] Redefined(IReadOnlyList<ExportVersion> versions) =>
        [.. versions.SelectMany(version => version.Categories).GroupBy(category => category.Key, category => category.Value, StringComparer.Ordinal)
            .Where(category => category.Count() < versions.Count || category.Contains(null) || category.Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(category => category.Key).Order(StringComparer.Ordinal)];

    private static ExportVersion VersionOf(ExportStanding standing) => standing.Versions.Single(version => version.Name == standing.Version);

    private static ExportSelection Selected(ExportStanding standing, ExportRequest request, IReadOnlyList<string> conditions, ExportFloors floors)
    {
        // A name the installation does not know ranks before the strictest, so no contract covers it.
        var ranks = conditions.Index().ToDictionary(condition => condition.Item, condition => condition.Index, StringComparer.Ordinal);
        int RankOf(string? condition) => condition is null ? 0 : ranks.GetValueOrDefault(condition, -1);
        bool IsStricter(ExportItem item) => RankOf(item.Condition) < RankOf(request.Condition);

        // Nothing of an emptied item leaves, so its condition binds nobody.
        var kept = standing.Items.Where(item => item.IsEmptied || !request.LeavesOut || !IsStricter(item)).ToList();
        var bound = kept.Where(item => !item.IsEmptied).ToList();
        var leaving = bound.Where(item => item.LeftOut is null).OrderBy(item => item.Code, StringComparer.Ordinal).ToList();
        var counts = VersionOf(standing).Categories.Select(category => new ExportCount(category.Key, leaving.Count(item => item.Categories.Contains(category.Key, StringComparer.Ordinal)))).ToList();
        var selection = new ExportSelection
        {
            Version = standing.Version,
            Items = [.. leaving.Select(item => item.Code)],
            Undecidable = [.. bound.Where(item => item.LeftOut is not null).Select(item => item.Code).Order(StringComparer.Ordinal)],
            LeftOut = [.. kept.Select(item => item.LeftOut).Concat(Enumerable.Repeat(ExportItem.Stricter, standing.Items.Count - kept.Count)).OfType<string>()
                .CountBy(reason => reason, StringComparer.Ordinal).OrderBy(reason => reason.Key, StringComparer.Ordinal).Select(reason => new ExportCount(reason.Key, reason.Value))],
            StaleSpans = standing.StaleSpans,
            Categories = counts,
            Ratio = counts.Count > 0 && counts.Min(category => category.Items) is > 0 and var smallest ? (decimal)counts.Max(category => category.Items) / smallest : null,
            Condition = bound.Select(item => item.Condition ?? conditions[0]).MinBy(RankOf),
            Digest = DigestOf(kept, standing, conditions[0], floors),
        };
        return selection with { Refusals = [.. OfConditions([.. bound.Where(IsStricter)], conditions[0]), .. OfFloors(selection, floors)] };
    }

    private static IEnumerable<ExportRefusal> OfConditions(List<ExportItem> stricter, string strictest) => stricter.Count == 0
        ? []
        : [new ExportRefusal(ExportRefusalKind.ConditionNotCovered) { Names = [.. stricter.Select(item => item.Condition ?? strictest).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], Measured = stricter.Count }];

    private static IEnumerable<ExportRefusal> OfUndeclared(ExportFloors floors)
    {
        (string Name, int? Limit)[] declared = [(nameof(floors.Items), floors.Items), (nameof(floors.PerCategory), floors.PerCategory), (nameof(floors.Ratio), floors.Ratio)];
        if (Array.FindAll(declared, floor => floor.Limit is null) is { Length: > 0 } missing)
        {
            yield return new ExportRefusal(ExportRefusalKind.FloorNotDeclared) { Names = [.. missing.Select(floor => floor.Name)] };
        }
    }

    // An empty category has no ratio, and no ratio is within the limit: were it let through, a refusal that goes away would tell that a category lost its last item.
    private static IEnumerable<ExportRefusal> OfFloors(ExportSelection selection, ExportFloors floors)
    {
        if (selection.Items.Count < floors.Items)
        {
            yield return new ExportRefusal(ExportRefusalKind.TooFewItems) { Measured = selection.Items.Count, Limit = floors.Items };
        }

        foreach (var category in selection.Categories.Where(category => category.Items < floors.PerCategory))
        {
            yield return new ExportRefusal(ExportRefusalKind.TooFewInCategory) { Names = [category.Name], Measured = category.Items, Limit = floors.PerCategory };
        }

        if (floors.Ratio is { } most && (selection.Ratio is null || selection.Ratio > most))
        {
            yield return new ExportRefusal(ExportRefusalKind.TooUneven) { Measured = selection.Ratio, Limit = most };
        }
    }

    // The readings of an item nobody could decide leave without its text, so they and its condition are part of what the digest is of. One left out for its condition leaves nothing, and only its absence changes the digest.
    private static string DigestOf(IEnumerable<ExportItem> kept, ExportStanding standing, string strictest, ExportFloors floors)
    {
        var limits = string.Create(CultureInfo.InvariantCulture, $"{floors.Items}\t{floors.PerCategory}\t{floors.Ratio}");
        var stale = standing.StaleSpans.ToString(CultureInfo.InvariantCulture);
        var lines = kept.OrderBy(item => item.Code, StringComparer.Ordinal)
            .Select(item => item.IsEmptied
                ? string.Join('\t', item.Code, item.LeftOut, item.ReadingsDigest)
                : string.Join('\t', item.Code, item.LeftOut ?? item.TextDigest, item.ReadingsDigest, item.Condition ?? strictest));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', [.. lines, stale, standing.Version, Schema, limits]))));
    }
}
