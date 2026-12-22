namespace Core.Tests.Properties.Measuring;

/// <summary>Where a drawn item is at one moment: read by nobody, by one person, by the two it is of, or resolved after the two read it apart.</summary>
internal readonly record struct Standing(bool OfTwo, int Stage, bool Undecided, bool Diverged, bool Repeated)
{
    internal bool Decided => OfTwo ? Stage == 3 || (Stage == 2 && !Diverged) : Stage == 1;

    internal bool Waiting => OfTwo && Stage == 1;

    internal bool Twice => Stage >= 2;

    internal bool Measured => Twice && !Repeated && !Undecided;

    internal bool Single => Stage == 1;

    internal bool LeftUndecided => Twice && !Repeated && Undecided;

    internal bool StoodFor => Twice && Repeated;

    /// <summary>Every way an item may go over so many moments, whatever was drawn: what someone who only sees the screens has to allow for.</summary>
    internal static Standing[][] Ways(int moments, bool everyoneTwice)
    {
        bool[] either = [false, true];
        var pairs = from undecided in either from diverged in either from repeated in either select new Standing(true, 0, undecided, diverged, repeated);
        Standing[] kinds = everyoneTwice ? [.. pairs] : [.. pairs, default];
        return [.. kinds.SelectMany(kind => Rising(moments, 0, Last(kind)).Select(stages => stages.Select(stage => kind with { Stage = stage }).ToArray()))];
    }

    private static int Last(Standing kind) => (kind.OfTwo, kind.Diverged) switch { (false, _) => 1, (true, false) => 2, _ => 3 };

    private static IEnumerable<int[]> Rising(int moments, int from, int last) =>
        moments == 0 ? [[]] : Enumerable.Range(from, last - from + 1).SelectMany(stage => Rising(moments - 1, stage, last).Select(rest => (int[])[stage, .. rest]));
}

/// <summary>A drawn item and when each of its steps happens.</summary>
internal sealed record DrawnItem(Standing Kind, double First, double Second, double Resolved)
{
    internal Standing At(double moment) => Kind with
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
