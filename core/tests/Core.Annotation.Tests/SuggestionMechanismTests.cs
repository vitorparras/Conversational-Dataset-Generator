using Core.Annotation.Suggesting;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;

namespace Core.Annotation.Tests;

/// <summary>
/// The mechanism of suggestion chosen by the configuration: none unless the exercise is named, and the exercise suggests the first category of the version, alone and principal,
/// under a version of its own; none suggests nothing and has no version.
/// </summary>
public sealed class SuggestionMechanismTests
{
    private static readonly Taxonomy Version = new(
        "ensaio-1",
        [new TaxonomyCategory("zqx-cat-b", "B", "zqx", [], [], "b"), new TaxonomyCategory("zqx-cat-a", "A", "zqx", [], [], "a")],
        [],
        [new("fora-da-taxonomia", "Motivo ZQX de fora")]);

    [Fact]
    public void ExerciseSuggestsTheFirstCategoryOfTheVersionAsPrincipal()
    {
        var suggestion = SuggestionMechanism.Exercise.Suggest(Version);

        Assert.NotNull(suggestion);
        Assert.Equal(("zqx-cat-b", "zqx-cat-b", "exercicio-1"), (string.Join(',', suggestion.Categories), suggestion.Principal, SuggestionMechanism.Exercise.Version));
    }

    [Fact]
    public void NoneSuggestsNothingAndHasNoVersion()
    {
        var suggestion = SuggestionMechanism.None.Suggest(Version);

        Assert.Equal((null, null), (suggestion, SuggestionMechanism.None.Version));
    }

    [Fact]
    public void NoneIsTheMechanismWhenNoneIsConfigured()
    {
        var mechanism = SuggestionConfiguration.MechanismOf(Loaded());

        Assert.Same(SuggestionMechanism.None, mechanism);
    }

    [Fact]
    public void ExerciseIsTheMechanismOnlyWhenNamed()
    {
        var mechanism = SuggestionConfiguration.MechanismOf(Loaded("--Suggestion:Kind=exercise"));

        Assert.Same(SuggestionMechanism.Exercise, mechanism);
    }

    [Fact]
    public void AnotherNameIsRefused()
    {
        var loaded = ClosedConfiguration.Load(new ConfigurationSchema([SuggestionConfiguration.Section]), new StrictArgumentsSource(["--Suggestion:Kind=Exercise"]));

        Assert.Equal(
            "valor não aceito para 'Suggestion:Kind': encontrado 'Exercise'; aceitos: exercise, none",
            Assert.Single(loaded.Problems).Describe());
    }

    private static IReadOnlyDictionary<string, string> Loaded(params string[] arguments) =>
        ClosedConfiguration.Load(new ConfigurationSchema([SuggestionConfiguration.Section]), new StrictArgumentsSource(arguments)).Values;
}
