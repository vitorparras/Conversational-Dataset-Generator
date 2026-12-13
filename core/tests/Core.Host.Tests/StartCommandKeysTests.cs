using System.Text.RegularExpressions;
using Core.Persistence.Tests.Fixtures;
using Core.Platform;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;

namespace Core.Host.Tests;

/// <summary>
/// The commands that start the core to serve, read from the files the operator follows and judged by the schema the core starts with: a key the core demands that one of them
/// leaves out fails here, before an operator meets the refusal.
/// </summary>
public sealed partial class StartCommandKeysTests
{
    private const string StartMarker = "--Host:Urls=";

    /// <summary>The values of the .env.example, by variable.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Example = DatabaseTool.ReadRepositoryLines(".env.example")
        .Where(line => !line.StartsWith('#') && line.Contains('=', StringComparison.Ordinal))
        .Select(line => line.Split('=', 2))
        .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

    private static readonly IReadOnlyList<string> Compose = DatabaseTool.ReadRepositoryLines("compose.yml");

    [Theory]
    [InlineData("README.md")]
    [InlineData("README_PT-BR.md")]
    [InlineData("docs/operacao/023-iniciar-o-nucleo-publicado.md")]
    public void TheStartCommandGivesEveryKeyTheCoreDemandsToServe(string document)
    {
        var command = StartCommand(DatabaseTool.ReadRepositoryLines(document));
        var arguments = Argument().Matches(command).Select(match => $"--{match.Groups[1].Value}=zqx");
        var environment = Variable().Matches(command).Select(match => KeyValuePair.Create<string, string?>(match.Groups[1].Value, "zqx"));

        var loaded = ClosedConfiguration.Load(HostConfiguration.Schema(migrating: false, comparing: false), new EnvironmentSource(environment), new StrictArgumentsSource(arguments));

        Assert.Contains("--Installation:Kind=demonstracao", command, StringComparison.Ordinal);
        Assert.Empty(loaded.Problems.Where(problem => problem.Kind == ConfigurationProblemKind.MissingKey).Select(problem => problem.Key));
    }

    /// <summary>The key is optional to the schema, but without it the draw of every sample is refused.</summary>
    [Theory]
    [InlineData("README.md")]
    [InlineData("README_PT-BR.md")]
    [InlineData("docs/operacao/023-iniciar-o-nucleo-publicado.md")]
    public void TheStartCommandGivesTheSizeOfTheReviewSample(string document)
    {
        var command = StartCommand(DatabaseTool.ReadRepositoryLines(document));

        Assert.Matches($@"(--{AdmissionConfiguration.SampleSizePath}|CDG_Ingestion__ReviewSampleSize)=[1-9]\d*\s", command);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("README_PT-BR.md")]
    public void TheReadmeNamesTheKeysARealInstallationAddsToTheStartCommand(string readme)
    {
        var text = string.Join('\n', DatabaseTool.ReadRepositoryLines(readme));

        Assert.Contains($"`--{SafekeepingConfiguration.LastRecoveryTestPath}`", text, StringComparison.Ordinal);
        Assert.Contains($"`--{SafekeepingConfiguration.HolderPath}`", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The core of the compose takes its environment, the shared one of the database included, filled from the example, and the file of its password from its entrypoint;
    /// both keys of the safekeeping reach it, and a real installation refuses each one only for still holding the example's value.
    /// </summary>
    [Fact]
    public void TheCoreOfTheComposeFilledFromTheExampleLoadsAndARealInstallationRefusesTheExampleSafekeeping()
    {
        var environment = ComposeEnvironment()
            .Concat(DatabaseTool.ReadRepositoryLines("core/entrypoint.sh").Select(line => Exported().Match(line)).Where(match => match.Success).Select(Pair))
            .ToList();

        var loaded = ClosedConfiguration.Load(HostConfiguration.Schema(migrating: false, comparing: false), new EnvironmentSource(environment));

        Assert.Empty(loaded.Problems);
        var refusals = SafekeepingConfiguration.Refusals(loaded.Values, InstallationKind.Real);

        Assert.Equal([SafekeepingConfiguration.LastRecoveryTestPath, SafekeepingConfiguration.HolderPath], refusals.Select(problem => problem.Key));
        Assert.All(refusals, problem => Assert.Equal(ConfigurationProblemKind.ValueNotAccepted, problem.Kind));
    }

    private static string StartCommand(IReadOnlyList<string> lines)
    {
        var start = lines.ToList().FindIndex(line => line.Contains("Core.Host ", StringComparison.Ordinal) && line.Contains(StartMarker, StringComparison.Ordinal));
        var end = lines.Skip(start).TakeWhile(line => line.EndsWith('\\')).Count();

        Assert.True(start >= 0, "o documento traz o comando de partida");
        return string.Join('\n', lines.Skip(start).Take(end + 1));
    }

    private static IEnumerable<KeyValuePair<string, string?>> ComposeEnvironment()
    {
        var shared = Compose.SkipWhile(line => line != "x-database-environment: &database-environment").Skip(1).TakeWhile(line => line.StartsWith("  ", StringComparison.Ordinal));
        var core = Compose.SkipWhile(line => line != "  core:").TakeWhile(line => line != "volumes:");

        return shared.Concat(core).Select(line => Entry().Match(line)).Where(match => match.Success).Select(Pair)
            .GroupBy(pair => pair.Key, StringComparer.Ordinal).Select(group => group.Last());
    }

    private static KeyValuePair<string, string?> Pair(Match match) =>
        KeyValuePair.Create<string, string?>(match.Groups[1].Value, Required().Replace(match.Groups[2].Value.Trim('"'), name => Example.GetValueOrDefault(name.Groups[1].Value, string.Empty)));

    [GeneratedRegex(@"--([A-Za-z]+:[A-Za-z]+)=")]
    private static partial Regex Argument();

    [GeneratedRegex(@"\b(CDG_\w+)=")]
    private static partial Regex Variable();

    [GeneratedRegex(@"^\s+(CDG_\w+): (.+)$")]
    private static partial Regex Entry();

    [GeneratedRegex(@"^export (CDG_\w+)=(.+)$")]
    private static partial Regex Exported();

    // Only the form the compose refuses to start without; a default in its place would reach the core unfilled; a variable the example lacks reaches it empty, and the core refuses it by name.
    [GeneratedRegex(@"\$\{(\w+):\?[^}]*\}")]
    private static partial Regex Required();
}
