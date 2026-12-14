using Core.Host.Tests.Logging;
using Core.Persistence.Tests.Fixtures;
using Core.Platform;
using Core.Platform.Configuration;
using Core.Platform.Startup;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>A real installation declares when its recovery was last tested and who holds the copy; a demonstration declares neither, and the real one's declaration reaches the startup line.</summary>
[Collection("console")]
public sealed class SafekeepingConfigurationTests
{
    private const string Date = "2026-10-01";
    private const string Holder = "PESSOA_2";

    // The values of the .env.example; StartCommandKeysTests proves the compose filled from it is refused.
    private const string ExampleDate = "2026-01-01";
    private const string ExampleHolder = "PESSOA_1";
    private const string OwnValue = "aceitos: um valor próprio, não um de exemplo";
    private const string GuideHolderArgument = "--Custody:Holder=";

    [Fact]
    public void RealInstallationWithoutTheDeclarationIsRefusedNamingBothKeys()
    {
        var refusals = SafekeepingConfiguration.Refusals(Values(), InstallationKind.Real);

        Assert.Equal([SafekeepingConfiguration.LastRecoveryTestPath, SafekeepingConfiguration.HolderPath], refusals.Select(problem => problem.Key));
        Assert.All(refusals, problem => Assert.Equal(ConfigurationProblemKind.MissingKey, problem.Kind));
    }

    [Fact]
    public void RealInstallationWithoutTheDateIsRefusedNamingTheDateOnly()
    {
        var refusals = SafekeepingConfiguration.Refusals(Values(holder: Holder), InstallationKind.Real);

        Assert.Equal(SafekeepingConfiguration.LastRecoveryTestPath, Assert.Single(refusals).Key);
    }

    [Fact]
    public void RealInstallationWithoutTheHolderIsRefusedNamingTheHolderOnly()
    {
        var refusals = SafekeepingConfiguration.Refusals(Values(date: Date), InstallationKind.Real);

        Assert.Equal(SafekeepingConfiguration.HolderPath, Assert.Single(refusals).Key);
    }

    [Theory]
    [InlineData("01/10/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-10-1")]
    [InlineData("2026-10-01T00:00:00")]
    [InlineData("ontem")]
    [InlineData(" 2026-01-01")]
    public void RealInstallationWithADateThatIsNotIsoIsRefusedSayingWhatItFound(string date)
    {
        var problem = Assert.Single(SafekeepingConfiguration.Refusals(Values(date, Holder), InstallationKind.Real));

        Assert.Equal(
            $"valor não aceito para 'Custody:LastRecoveryTest': encontrado '{date}'; aceitos: uma data ISO, yyyy-MM-dd",
            problem.Describe());
    }

    [Fact]
    public void RealInstallationWithTheExampleValuesIsRefusedNamingEachKeyThatNeedsItsOwn()
    {
        var refusals = SafekeepingConfiguration.Refusals(Values(ExampleDate, ExampleHolder), InstallationKind.Real);

        Assert.Equal([SafekeepingConfiguration.LastRecoveryTestPath, SafekeepingConfiguration.HolderPath], refusals.Select(problem => problem.Key));
        Assert.All(refusals, problem => Assert.Equal(ConfigurationProblemKind.ValueNotAccepted, problem.Kind));
    }

    [Fact]
    public void RealInstallationWithTheExampleDateIsRefusedSayingItNeedsItsOwnValue()
    {
        var problem = Assert.Single(SafekeepingConfiguration.Refusals(Values(ExampleDate, Holder), InstallationKind.Real));

        Assert.Equal(
            $"valor não aceito para 'Custody:LastRecoveryTest': encontrado '{ExampleDate}'; {OwnValue}",
            problem.Describe());
    }

    [Fact]
    public void RealInstallationWithTheExampleHolderIsRefusedWithoutEchoingIt()
    {
        var problem = Assert.Single(SafekeepingConfiguration.Refusals(Values(Date, ExampleHolder), InstallationKind.Real));

        Assert.Equal(
            "valor não aceito para 'Custody:Holder': encontrado [valor sensível, não exibido]; " + OwnValue,
            problem.Describe());
    }

    [Theory]
    [InlineData("pessoa_1")]
    [InlineData(" PESSOA_1 ")]
    [InlineData("Pessoa_1\t")]
    [InlineData("QUEM_DETEM")]
    [InlineData(" quem_detem")]
    public void RealInstallationWithAnExampleHolderInAnyCaseOrWithSpacesAtTheEndsIsRefused(string holder)
    {
        var problem = Assert.Single(SafekeepingConfiguration.Refusals(Values(Date, holder), InstallationKind.Real));

        Assert.Equal((SafekeepingConfiguration.HolderPath, ConfigurationProblemKind.ValueNotAccepted), (problem.Key, problem.Kind));
    }

    [Fact]
    public void RealInstallationWithTheHolderMarkerOfTheInstallationGuideIsRefused()
    {
        var marker = DatabaseTool.ReadRepositoryLines("docs/operacao/024-arquivos-de-custodia-da-chave.md")
            .Single(line => line.Contains(GuideHolderArgument, StringComparison.Ordinal))
            .Split(GuideHolderArgument)[1].Split(' ')[0];

        var problem = Assert.Single(SafekeepingConfiguration.Refusals(Values(Date, marker), InstallationKind.Real));

        Assert.Equal((SafekeepingConfiguration.HolderPath, ConfigurationProblemKind.ValueNotAccepted), (problem.Key, problem.Kind));
    }

    [Fact]
    public void DemonstrationAcceptsTheExampleValues() =>
        Assert.Empty(SafekeepingConfiguration.Refusals(Values(ExampleDate, ExampleHolder), InstallationKind.Demonstration));

    [Fact]
    public void RealInstallationWithTheDeclarationIsNotRefused() =>
        Assert.Empty(SafekeepingConfiguration.Refusals(Values(Date, Holder), InstallationKind.Real));

    [Fact]
    public void DemonstrationNeedsNoDeclaration() =>
        Assert.Empty(SafekeepingConfiguration.Refusals(Values(), InstallationKind.Demonstration));

    [Fact]
    public void DeclarationHoldsTheDateAndTheHolderAsWritten()
    {
        var declaration = SafekeepingConfiguration.Declaration(Values(Date, Holder));

        Assert.Equal(new SafekeepingDeclaration(Date, Holder), declaration);
    }

    [Fact]
    public void DeclarationIsNoneWhenOneOfTheKeysIsMissing()
    {
        Assert.Null(SafekeepingConfiguration.Declaration(Values(date: Date)));
        Assert.Null(SafekeepingConfiguration.Declaration(Values(holder: Holder)));
    }

    [Fact]
    public void StartupLineOfARealInstallationCarriesTheDateAndErasesTheHolder()
    {
        var line = ComposedConsole.LineWrittenBy(logger => InstallationConfiguration.Announce(
            logger,
            new ServiceCollection().AddSingleton(new Installation(InstallationKind.Real)).AddSingleton(new SafekeepingDeclaration(Date, Holder))
                .AddSingleton(new StartupReport([], DateTimeOffset.UnixEpoch)).BuildServiceProvider()));

        Assert.Contains("Instalação real", line, StringComparison.Ordinal);
        Assert.Contains($"LastRecoveryTest={Date}", line, StringComparison.Ordinal);
        Assert.Contains("Holder=", line, StringComparison.Ordinal);
        Assert.DoesNotContain(Holder, line, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Values(string? date = null, string? holder = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (date is not null)
        {
            values[SafekeepingConfiguration.LastRecoveryTestPath] = date;
        }

        if (holder is not null)
        {
            values[SafekeepingConfiguration.HolderPath] = holder;
        }

        return values;
    }
}
