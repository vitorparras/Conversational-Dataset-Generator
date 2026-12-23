using Core.Ingestion.Contracts.Reversal;

namespace Core.Ingestion.Tests.Reversal;

/// <summary>
/// The authorization of a request to reverse a marker (issue 104): only another person of the curation of the domain authorizes, never who asked, and until a moment that has not
/// passed yet, at most the last day of the term asked counted from the day it is given, in universal time (issue 915).
/// </summary>
public sealed class ReversalAuthorizationRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static readonly ReversalAuthorizationAsk ByAnotherCurator = new()
    {
        RequestedBy = 7,
        AuthorizedBy = 8,
        AuthorizerIsCuration = true,
        ValidUntil = Now.AddDays(30),
        TermDays = 30,
        Now = Now,
    };

    /// <summary>The first instant past the last day of the term asked: the thirty days counted from the 25th of November end with the 25th of December.</summary>
    private static readonly DateTimeOffset PastTheTerm = new(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);

    public static TheoryData<ReversalAuthorizationAsk, ReversalAuthorizationVerdict> Refused => new()
    {
        { ByAnotherCurator with { AuthorizedBy = 7 }, ReversalAuthorizationVerdict.OwnRequest },
        { ByAnotherCurator with { AuthorizerIsCuration = false }, ReversalAuthorizationVerdict.NotCuration },
        { ByAnotherCurator with { AuthorizedBy = 7, AuthorizerIsCuration = false }, ReversalAuthorizationVerdict.NotCuration },
        { ByAnotherCurator with { ValidUntil = Now }, ReversalAuthorizationVerdict.TermInThePast },
        { ByAnotherCurator with { ValidUntil = Now.AddTicks(-1) }, ReversalAuthorizationVerdict.TermInThePast },
        { ByAnotherCurator with { ValidUntil = PastTheTerm }, ReversalAuthorizationVerdict.LongerThanAsked },
        { ByAnotherCurator with { ValidUntil = Now.AddDays(365) }, ReversalAuthorizationVerdict.LongerThanAsked },
        { ByAnotherCurator with { ValidUntil = Now.AddDays(2), TermDays = 1 }, ReversalAuthorizationVerdict.LongerThanAsked },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void AuthorizationThatIsNotByAnotherCuratorUntilAMomentToComeIsRefused(ReversalAuthorizationAsk ask, ReversalAuthorizationVerdict verdict) =>
        Assert.Equal(verdict, ReversalAuthorizationRule.Judge(ask));

    [Fact]
    public void AuthorizationNotGivenIsRefused() => Assert.Throws<ArgumentNullException>("ask", () => ReversalAuthorizationRule.Judge(null!));

    [Fact]
    public void AnotherCuratorAuthorizesUntilAMomentToCome()
    {
        var verdict = ReversalAuthorizationRule.Judge(ByAnotherCurator with { ValidUntil = Now.AddTicks(1) });

        Assert.Equal(ReversalAuthorizationVerdict.Authorized, verdict);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(29)]
    public void AuthorizationUntilTheLastDayOfTheTermOrShorterIsAccepted(int daysBefore)
    {
        var verdict = ReversalAuthorizationRule.Judge(ByAnotherCurator with { ValidUntil = PastTheTerm.AddDays(-daysBefore).AddTicks(-1) });

        Assert.Equal(ReversalAuthorizationVerdict.Authorized, verdict);
    }

    [Fact]
    public void LastDayOfTheTermIsCountedFromTheDayOfTheAuthorizationAndNotFromItsHour()
    {
        var lateInTheDay = ByAnotherCurator with { Now = new DateTimeOffset(2026, 11, 25, 23, 59, 0, TimeSpan.Zero) };

        var verdicts = (ReversalAuthorizationRule.Judge(lateInTheDay with { ValidUntil = PastTheTerm.AddTicks(-1) }), ReversalAuthorizationRule.Judge(lateInTheDay with { ValidUntil = PastTheTerm }));

        Assert.Equal((ReversalAuthorizationVerdict.Authorized, ReversalAuthorizationVerdict.LongerThanAsked), verdicts);
    }

    [Fact]
    public void DaysOfTheTermAreTheDaysInUniversalTimeWhateverTheOffsetOfTheInstants()
    {
        // 22:00 at -03:00 on the 25th is already the 26th in universal time, so the last day of thirty is the 26th of December, which at -03:00 ends at 20:59:59.
        var lateAtMinusThree = ByAnotherCurator with { Now = new DateTimeOffset(2026, 11, 25, 22, 0, 0, TimeSpan.FromHours(-3)) };
        var lastSecond = new DateTimeOffset(2026, 12, 26, 20, 59, 59, TimeSpan.FromHours(-3));

        var verdicts = (
            ReversalAuthorizationRule.Judge(lateAtMinusThree with { ValidUntil = lastSecond }),
            ReversalAuthorizationRule.Judge(lateAtMinusThree with { ValidUntil = lastSecond.AddSeconds(1) }));

        Assert.Equal((ReversalAuthorizationVerdict.Authorized, ReversalAuthorizationVerdict.LongerThanAsked), verdicts);
    }

    [Fact]
    public void DayThatEndedInUniversalTimeIsPastWhileItIsStillTheLocalDay()
    {
        // 21:30 at -03:00 on the 25th is already 00:30 of the 26th in universal time, so the 25th is over.
        var atTheTurn = ByAnotherCurator with { Now = new DateTimeOffset(2026, 11, 25, 21, 30, 0, TimeSpan.FromHours(-3)) };

        var verdict = ReversalAuthorizationRule.Judge(atTheTurn with { ValidUntil = new DateTimeOffset(2026, 11, 25, 23, 59, 59, TimeSpan.Zero) });

        Assert.Equal(ReversalAuthorizationVerdict.TermInThePast, verdict);
    }

    [Fact]
    public void OwnRequestIsRefusedBeforeItsTermIsLookedAt()
    {
        var verdict = ReversalAuthorizationRule.Judge(ByAnotherCurator with { AuthorizedBy = 7, ValidUntil = Now.AddDays(-1) });

        Assert.Equal(ReversalAuthorizationVerdict.OwnRequest, verdict);
    }

    [Theory]
    [InlineData(8L, true, ReversalAuthorizationVerdict.Authorized)]
    [InlineData(7L, true, ReversalAuthorizationVerdict.OwnRequest)]
    [InlineData(8L, false, ReversalAuthorizationVerdict.NotCuration)]
    public void DeclineIsJudgedWithoutATerm(long decidedBy, bool curation, ReversalAuthorizationVerdict verdict)
    {
        var judged = ReversalAuthorizationRule.Judge(ByAnotherCurator with { AuthorizedBy = decidedBy, AuthorizerIsCuration = curation, ValidUntil = null });

        Assert.Equal(verdict, judged);
    }
}
