namespace Core.Tests.Properties.Measuring;

/// <summary>Where a drawn item is at one moment: read by nobody, by one person, by the two it is of, or resolved after the two read it apart.</summary>
/// <param name="OfTwo">Whether two people read it, and not one.</param>
/// <param name="Stage">How many of its steps are done.</param>
/// <param name="Undecided">Whether somebody does not decide it.</param>
/// <param name="Diverged">Whether the two read it apart.</param>
/// <param name="Repeated">Whether another occurrence of the message stands for it.</param>
/// <param name="Reason">Why the opinion leaves it out at the end, one of two reasons; zero when it does not.</param>
/// <param name="Gone">Whether its text was emptied: only a measurement still counts it.</param>
internal readonly record struct Standing(bool OfTwo, int Stage, bool Undecided, bool Diverged, bool Repeated, int Reason = 0, bool Gone = false)
{
    /// <summary>The reasons there are.</summary>
    internal const int Reasons = 2;

    internal bool Decided => !Gone && (OfTwo ? Stage == 3 || (Stage == 2 && !Diverged) : Stage == 1);

    internal bool Waiting => !Gone && OfTwo && Stage == 1;

    internal bool Twice => Stage >= 2;

    internal bool Measured => Twice && !Repeated && !Undecided;

    internal bool Single => Stage == 1;

    internal bool LeftUndecided => Twice && !Repeated && Undecided;

    internal bool StoodFor => Twice && Repeated;

    internal bool Open => !Gone && OfTwo && Stage == 2 && Diverged;

    internal bool LeftOut => Decided && Reason > 0;

    /// <summary>Whether an opinion of before decision 0123 counts it as resolved, and one of after it leaves it out: its resolution chose a reading that did not decide.</summary>
    internal bool OnceResolved => LeftOut && Diverged && Undecided;

    /// <summary>Every way an item may go over so many moments, whatever was drawn: what someone who only sees the screens has to allow for.</summary>
    internal static Standing[][] Ways(int moments, bool everyoneTwice, params int[] fewer)
    {
        bool[] either = [false, true];

        // Two who read it alike leave it out when they did not decide it, and only then; a resolution may either way.
        var pairs =
            from undecided in either
            from diverged in either
            from repeated in either
            from reason in Enumerable.Range(0, Reasons + 1)
            where diverged || undecided == reason > 0
            select new Standing(true, 0, undecided, diverged, repeated, reason);
        var alone = Enumerable.Range(0, Reasons + 1).Select(reason => default(Standing) with { Reason = reason });
        Standing[] kinds = everyoneTwice ? [.. pairs] : [.. pairs, .. alone];
        return [.. kinds.SelectMany(kind => Rising(moments, 0, Last(kind)).Select(stages => stages.Select(stage => kind with { Stage = stage }).ToArray()))
            .SelectMany(way => fewer.Select(from => way.Select((one, at) => at < from ? one : way[from] with { Gone = true }).ToArray()).Prepend(way))];
    }

    private static int Last(Standing kind) => (kind.OfTwo, kind.Diverged) switch { (false, _) => 1, (true, false) => 2, _ => 3 };

    private static IEnumerable<int[]> Rising(int moments, int from, int last) =>
        moments == 0 ? [[]] : Enumerable.Range(from, last - from + 1).SelectMany(stage => Rising(moments - 1, stage, last).Select(rest => (int[])[stage, .. rest]));
}

/// <summary>A drawn item and when each of its steps happens.</summary>
internal sealed record DrawnItem(Standing Kind, double First, double Second, double Resolved)
{
    /// <summary>When its text is emptied: it goes no further.</summary>
    internal double Emptied { get; init; } = double.PositiveInfinity;

    internal Standing At(double moment) => Reached(Math.Min(moment, Emptied)) with { Gone = Emptied <= moment };

    private Standing Reached(double moment) => Kind with
    {
        Stage = (Kind.OfTwo, Kind.Diverged) switch
        {
            (true, true) when Resolved <= moment => 3,
            (true, _) when Second <= moment => 2,
            _ when First <= moment => 1,
            _ => 0,
        },
    };
}
