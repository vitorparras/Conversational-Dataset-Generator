using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of an attempt to start the language service again: by the system, about the attempt, with a step for each result.</summary>
public sealed class CustodyServiceRestartEventTests
{
    [Theory]
    [InlineData(1, true, CustodyStep.LanguageServiceRestarted)]
    [InlineData(3, false, CustodyStep.LanguageServiceNotRestarted)]
    public void RestartNamesTheAttemptAndTheResultAndNothingElse(int attempt, bool back, CustodyStep step)
    {
        var restart = CustodyEvent.LanguageServiceRestart(attempt, back);

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.LanguageService, attempt), step, CustodyReason.AdministrativeAct, null),
            (restart.Author, restart.Item, restart.Step, restart.Reason, restart.Reference));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RestartWithoutAnAttemptIsNoEvent(int attempt) =>
        Assert.Equal("attempt", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.LanguageServiceRestart(attempt, back: true)).ParamName);
}
