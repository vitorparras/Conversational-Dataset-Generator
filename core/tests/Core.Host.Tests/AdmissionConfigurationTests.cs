using Core.Host.Supervision;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host.Tests;

/// <summary>
/// The conditions of origin the installation knows (#85): every installation declares them, from the most restrictive to the most permissive, with no default anywhere; a list that is empty
/// in some place, repeats a name or holds what is not a name is refused saying what was found and what is accepted; and the configuration in force shows the list in full, with the origin
/// of the value and the most restrictive marked (CA-4).
/// </summary>
public sealed class AdmissionConfigurationTests
{
    private const string Key = "Ingestion:Conditions";
    private const string Declared = "restrita,intermediaria,permissiva";

    [Fact]
    public void ListNotDeclaredIsRefusedAsMissingAndNamesTheKey()
    {
        var loaded = Loaded(AdmissionConfiguration.Section);

        var problem = Assert.Single(loaded.Problems);
        Assert.Equal((ConfigurationProblemKind.MissingKey, Key), (problem.Kind, problem.Key));
        Assert.Contains($"'{Key}'", problem.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void ListDeclaredIsTheOneTheInstallationRunsWithInTheOrderGiven()
    {
        var loaded = Loaded(AdmissionConfiguration.Section, $"--{Key}=restrita, intermediaria ,permissiva");

        var conditions = AdmissionConfiguration.Conditions(loaded.Values);

        Assert.Empty(AdmissionConfiguration.Refusals(loaded.Values));
        Assert.Equal(["restrita", "intermediaria", "permissiva"], conditions.Names);
        Assert.Equal("restrita", conditions.MostRestrictive);
    }

    [Theory]
    [InlineData("restrita,restrita")]
    [InlineData("restrita,permissiva,restrita")]
    [InlineData("restrita,,permissiva")]
    [InlineData("restrita,")]
    [InlineData(",restrita")]
    [InlineData("Restrita")]
    [InlineData("1restrita")]
    [InlineData("_restrita")]
    [InlineData("com espaco")]
    [InlineData("com-traco")]
    [InlineData("acentuação")]
    public void ListThatRepeatsOrIsEmptyInSomePlaceOrHoldsWhatIsNotANameIsRefusedSayingWhatWasFoundAndWhatIsAccepted(string declared)
    {
        var loaded = Loaded(AdmissionConfiguration.Section, $"--{Key}={declared}");

        var problem = Assert.Single(AdmissionConfiguration.Refusals(loaded.Values));

        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, Key), (problem.Kind, problem.Key));
        Assert.Contains($"'{declared}'", problem.Describe(), StringComparison.Ordinal);
        Assert.Contains(AdmissionConfiguration.Accepted, problem.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void NameOfSixtyFourCharactersIsRefusedAndOneOfSixtyThreeIsAccepted()
    {
        var accepted = Loaded(AdmissionConfiguration.Section, $"--{Key}={new string('a', 63)}");
        var refused = Loaded(AdmissionConfiguration.Section, $"--{Key}={new string('a', 64)}");

        Assert.Empty(AdmissionConfiguration.Refusals(accepted.Values));
        _ = Assert.Single(AdmissionConfiguration.Refusals(refused.Values));
    }

    [Fact]
    public void ListBlankIsRefusedAsEmptyBeforeAnyJudgmentOfTheNames()
    {
        var loaded = Loaded(AdmissionConfiguration.Section, $"--{Key}= ");

        Assert.Equal(ConfigurationProblemKind.EmptyValue, Assert.Single(loaded.Problems).Kind);
    }

    [Fact]
    public void MigrationModeDoesNotRequireTheListButStillRefusesOneDeclaredThatIsWrong()
    {
        var absent = Loaded(AdmissionConfiguration.SectionWhenMigrating);
        var wrong = Loaded(AdmissionConfiguration.SectionWhenMigrating, $"--{Key}=restrita,restrita");

        Assert.Empty(absent.Problems);
        Assert.Empty(AdmissionConfiguration.Refusals(absent.Values));
        _ = Assert.Single(AdmissionConfiguration.Refusals(wrong.Values));
    }

    [Fact]
    public void SizeNotDeclaredIsTenMebibytesInEveryMode()
    {
        var required = Loaded(AdmissionConfiguration.Section, $"--{Key}={Declared}");
        var migrating = Loaded(AdmissionConfiguration.SectionWhenMigrating);

        Assert.Equal(10_485_760L, AdmissionConfiguration.MaxBytes(required.Values));
        Assert.Equal(10_485_760L, AdmissionConfiguration.MaxBytes(migrating.Values));
        Assert.Empty(AdmissionConfiguration.Refusals(required.Values));
        Assert.Empty(AdmissionConfiguration.Refusals(migrating.Values));
    }

    [Theory]
    [InlineData("1", 1L)]
    [InlineData("2", 2L)]
    [InlineData("16777215", 16_777_215L)]
    [InlineData("16777216", 16_777_216L)]
    public void SizeFromOneByteUpToSixteenMebibytesIsAcceptedAsDeclared(string declared, long bytes)
    {
        var loaded = Loaded(AdmissionConfiguration.SectionWhenMigrating, $"--{AdmissionConfiguration.MaxBytesPath}={declared}");

        Assert.Empty(AdmissionConfiguration.Refusals(loaded.Values));
        Assert.Equal(bytes, AdmissionConfiguration.MaxBytes(loaded.Values));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("16777217")]
    [InlineData("1073741824")]
    [InlineData("99999999999999999999")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1.5")]
    [InlineData("1,5")]
    [InlineData("dez")]
    [InlineData("10MB")]
    public void SizeOutOfRangeOrNotAWholeNumberIsRefusedSayingWhatWasFoundAndWhatIsAccepted(string declared)
    {
        var loaded = Loaded(AdmissionConfiguration.SectionWhenMigrating, $"--{AdmissionConfiguration.MaxBytesPath}={declared}");

        var problem = Assert.Single(AdmissionConfiguration.Refusals(loaded.Values));

        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, AdmissionConfiguration.MaxBytesPath), (problem.Kind, problem.Key));
        Assert.Contains($"'{declared}'", problem.Describe(), StringComparison.Ordinal);
        Assert.Contains(AdmissionConfiguration.MaxBytesAccepted, problem.Describe(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void SizeEmptyOrBlankIsRefusedAsEmptyBeforeAnyJudgmentOfTheNumber(string declared)
    {
        var loaded = Loaded(AdmissionConfiguration.Section, $"--{Key}={Declared}", $"--{AdmissionConfiguration.MaxBytesPath}={declared}");

        var problem = Assert.Single(loaded.Problems);

        Assert.Equal((ConfigurationProblemKind.EmptyValue, AdmissionConfiguration.MaxBytesPath), (problem.Kind, problem.Key));
    }

    [Fact]
    public void ASizeWrongAndAListWrongAreRefusedTogether()
    {
        var loaded = Loaded(AdmissionConfiguration.Section, $"--{Key}=restrita,restrita", $"--{AdmissionConfiguration.MaxBytesPath}=0");

        Assert.Equal([Key, AdmissionConfiguration.MaxBytesPath], AdmissionConfiguration.Refusals(loaded.Values).Select(problem => problem.Key));
    }

    [Fact]
    public void TheHostRefusesAWrongListTogetherWithTheOtherRefusals()
    {
        var loaded = ClosedConfiguration.Load(
            new ConfigurationSchema(
                [AdmissionConfiguration.Section, InstallationConfiguration.Section, SafekeepingConfiguration.Section, LanguageServiceConfiguration.Section]),
            new StrictArgumentsSource([$"--{Key}=restrita,restrita", "--Installation:Kind=demonstracao"]));

        var refusals = HostRefusals.Of(loaded.Values, TimeSpan.FromSeconds(1));

        Assert.Contains(refusals, problem => problem.Key == Key);
    }

    [Fact]
    public void ConfigurationInForceShowsTheWholeListWithTheOriginThatWonAndTheMostRestrictiveMarked()
    {
        var loaded = ClosedConfiguration.Load(
            new ConfigurationSchema([AdmissionConfiguration.Section]),
            new EnvironmentSource([KeyValuePair.Create<string, string?>("CDG_Ingestion__Conditions", "livre,restrita")]),
            new StrictArgumentsSource([$"--{Key}={Declared}"]));

        var entry = Assert.Single(loaded.View.Entries, candidate => candidate.Key == Key);
        var size = Assert.Single(loaded.View.Entries, candidate => candidate.Key == AdmissionConfiguration.MaxBytesPath);

        Assert.Equal(new EffectiveEntry(Key, Declared, ConfigurationOrigin.Argument, "mais restrita: restrita"), entry);
        Assert.Equal(new EffectiveEntry(AdmissionConfiguration.MaxBytesPath, "10485760", ConfigurationOrigin.Default), size);
    }

    [Fact]
    public void ListFromTheEnvironmentIsShownWithTheEnvironmentAsOriginAndItsOwnFirstNameMarked()
    {
        var loaded = ClosedConfiguration.Load(
            new ConfigurationSchema([AdmissionConfiguration.Section]),
            new EnvironmentSource([KeyValuePair.Create<string, string?>("CDG_Ingestion__Conditions", "sigilosa,livre")]));

        var entry = Assert.Single(loaded.View.Entries, candidate => candidate.Key == Key);

        Assert.Equal(("sigilosa,livre", ConfigurationOrigin.Environment, "mais restrita: sigilosa"), (entry.Value, entry.Origin, entry.Mark));
    }

    [Fact]
    public void KeyThatHasNoNoteAboutItsValueShowsNone()
    {
        var loaded = ClosedConfiguration.Load(new ConfigurationSchema([PasswordConfiguration.Section]), new StrictArgumentsSource(["--Passwords:WorkFactor=7", "--Passwords:ResetLinkLifetime=01:00:00", "--Passwords:ResetLinkAddress=https://cdg.example"]));

        Assert.Null(Assert.Single(loaded.View.Entries, entry => entry.Key == PasswordConfiguration.WorkFactorPath).Mark);
    }

    [Fact]
    public void TheShippedSettingsFileDoesNotGiveTheList()
    {
        var shipped = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json"));

        Assert.DoesNotContain("Ingestion", shipped, StringComparison.Ordinal);
        Assert.DoesNotContain("Conditions", shipped, StringComparison.Ordinal);
    }

    private static ConfigurationLoadResult Loaded(ConfigurationSection section, params string[] arguments) =>
        ClosedConfiguration.Load(new ConfigurationSchema([section]), new StrictArgumentsSource(arguments));
}
