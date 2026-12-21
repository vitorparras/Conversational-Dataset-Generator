using Core.Host.Screens;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Endpoints;

/// <summary>What the form of a divergence sent, read into a resolution, or given back with what it lacks said at its field.</summary>
internal static class DivergenceAnswer
{
    /// <summary>The form as it was sent, with the error of each field; and the resolution it asks for, none while there is an error.</summary>
    internal static (DivergenceScreen.Given Given, DivergenceResolution? Asked) Of(IFormCollection form, (int Domain, long Reader, long Divergence) of)
    {
        var (decision, motive) = (form[DivergenceScreen.DecisionField].ToString(), form[DivergenceScreen.MotiveField].ToString());
        int? chosen = decision switch
        {
            DivergenceTexts.First => 1,
            DivergenceTexts.Second => 2,
            _ => null,
        };
        var decided = chosen is not null || string.Equals(decision, DivergenceTexts.Neither, StringComparison.Ordinal);
        var read = DivergenceTexts.MotiveOf(motive);
        var given = new DivergenceScreen.Given(decision, motive)
        {
            DecisionError = decided ? null : DivergenceScreen.DecisionMissing,
            MotiveError = read switch
            {
                null => DivergenceScreen.MotiveMissing,
                { Chooses: var chooses } when decided && chooses != chosen.HasValue => DivergenceScreen.MotiveOfTheOther,
                _ => null,
            },
        };
        return given.Refused || read is not { } asked
            ? (given, null)
            : (given, new DivergenceResolution(of.Domain, of.Reader, of.Divergence, asked.Motive) { ChosenReading = chosen, UndecidedReason = asked.Reason });
    }
}
