using System.Globalization;

namespace Core.Tests.Properties.Measuring;

/// <summary>A drawn campaign written as data, so that one found by a draw may be kept as a case of a test, and read back.</summary>
internal static class WrittenCampaign
{
    /// <summary>When it closed, its visits, its items and how many opinions are of before decision 0123, if any, as the cases kept of a test have them.</summary>
    internal static string Of(DrawnCampaign campaign)
    {
        double[] moments = [.. campaign.Visits.Select(visit => visit.Moment).Distinct()];
        var visits = campaign.Visits.Select(visit => $"{visit.Screen}@{Written(visit.Moment)}");
        var items = campaign.Items.GroupBy(item => KindOf(item.Kind) + ":" + string.Concat(moments.Select(item.At).Select(one => (char)((one.Gone ? 'a' : '0') + one.Stage)))).Select(alike => $"{alike.Count()}x{alike.Key}");
        return $"{(double.IsFinite(campaign.Closed) ? Written(campaign.Closed) : "double.PositiveInfinity")}, \"{string.Join(' ', visits)}\", \"{string.Join(' ', items)}\"{(campaign.OldOpinions > 0 ? $", {campaign.OldOpinions}" : null)}";

        static string Written(double moment) => moment.ToString("R", CultureInfo.InvariantCulture);
        static string KindOf(Standing kind) => $"{(kind.OfTwo ? 2 : 1)}{(kind.Undecided ? "u" : null)}{(kind.Diverged ? "d" : null)}{(kind.Repeated ? "r" : null)}{kind.Reason}";
    }

    /// <summary>The campaign of what was written: how many items, of how many people, undecided (u), diverged (d) or repeated (r), the reason, and how far each was read at each moment.</summary>
    internal static DrawnCampaign Read(double closed, string screens, string items, int oldOpinions = 0)
    {
        (double Moment, Visited)[] visits = [.. screens.Split(' ').Select(visit => visit.Split('@')).Select(visit => (double.Parse(visit[1], CultureInfo.InvariantCulture), Enum.Parse<Visited>(visit[0])))];
        double[] moments = [.. visits.Select(visit => visit.Moment).Distinct()];
        DrawnItem[] read = [.. items.Split(' ').SelectMany(Alike)];
        return new DrawnCampaign(read, EveryoneTwice: read.All(item => item.Kind.OfTwo), visits) { Closed = closed, OldOpinions = oldOpinions };

        IEnumerable<DrawnItem> Alike(string written)
        {
            var (kind, stages) = (written[..written.IndexOf(':', StringComparison.Ordinal)], written[(written.IndexOf(':', StringComparison.Ordinal) + 1)..]);
            var (count, traits) = (int.Parse(kind.Split('x')[0], CultureInfo.InvariantCulture), kind.Split('x')[1]);
            double Reaches(char stage) => stages.Zip(moments).Where(reached => (reached.First >= 'a' ? reached.First - 'a' + '0' : reached.First) >= stage).Select(reached => reached.Second).FirstOrDefault(double.PositiveInfinity);
            return Enumerable.Repeat(new DrawnItem(new Standing(traits[0] == '2', 0, traits.Contains('u'), traits.Contains('d'), traits.Contains('r'), traits[^1] - '0'), Reaches('1'), Reaches('2'), Reaches('3')) { Emptied = stages.Zip(moments).Where(reached => reached.First >= 'a').Select(reached => reached.Second).FirstOrDefault(double.PositiveInfinity) }, count);
        }
    }
}
