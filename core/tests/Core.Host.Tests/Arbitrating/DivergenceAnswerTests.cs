using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Arbitrating;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Arbitrating;

/// <summary>What the form of a divergence is read into: a reading with a motive of the ones of choosing, or neither with one of the ones of not deciding, and nothing else.</summary>
public sealed class DivergenceAnswerTests
{
    private const string Undecided = DivergenceTexts.Neither;

    [Theory]
    [InlineData("1", "nao-cabe", 1, ResolutionMotive.OtherDoesNotFit, null)]
    [InlineData("2", "ambigua", 2, ResolutionMotive.DefinitionAmbiguous, null)]
    [InlineData("1", "sem-contexto", 1, ResolutionMotive.OtherLackedContext, null)]
    [InlineData("2", "outro", 2, ResolutionMotive.Other, null)]
    [InlineData(Undecided, "nenhuma", null, ResolutionMotive.NeitherFits, null)]
    [InlineData(Undecided, "razao:zqx-razao", null, ResolutionMotive.TaxonomyReason, "zqx-razao")]
    public void WholeFormAsksForTheResolution(string decision, string motive, int? reading, ResolutionMotive expected, string? reason)
    {
        var (given, asked) = Read(decision, motive);

        Assert.False(given.Refused);
        Assert.Equal(new DivergenceResolution(1, 7, 9, expected) { ChosenReading = reading, UndecidedReason = reason }, asked);
    }

    [Theory]
    [InlineData("", "", DivergenceScreen.DecisionMissing, DivergenceScreen.MotiveMissing)]
    [InlineData("3", "outro", DivergenceScreen.DecisionMissing, null)]
    [InlineData("1", "", null, DivergenceScreen.MotiveMissing)]
    [InlineData("1", "zqx", null, DivergenceScreen.MotiveMissing)]
    [InlineData(Undecided, "razao:", null, DivergenceScreen.MotiveMissing)]
    [InlineData("1", "nenhuma", null, DivergenceScreen.MotiveOfTheOther)]
    [InlineData("2", "razao:zqx-razao", null, DivergenceScreen.MotiveOfTheOther)]
    [InlineData(Undecided, "outro", null, DivergenceScreen.MotiveOfTheOther)]
    public void FormThatLacksSomethingAsksForNothingAndSaysWhatAtTheField(string decision, string motive, string? ofTheDecision, string? ofTheMotive)
    {
        var (given, asked) = Read(decision, motive);

        Assert.Null(asked);
        Assert.Equal((decision, motive, ofTheDecision, ofTheMotive), (given.Decision, given.Motive, given.DecisionError, given.MotiveError));
    }

    private static (DivergenceScreen.Given Given, DivergenceResolution? Asked) Read(string decision, string motive) => DivergenceAnswer.Of(
        new FormCollection(new Dictionary<string, StringValues>(StringComparer.Ordinal) { [DivergenceScreen.DecisionField] = decision, [DivergenceScreen.MotiveField] = motive }), (1, 7, 9));
}
