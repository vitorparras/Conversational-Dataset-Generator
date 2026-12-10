using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Hosts;

/// <summary>The running host, entered, shows on its screen the configuration in force with the origin that won for each key; the keys that hide their value show it hidden.</summary>
[Trait("Category", "Database")]
public sealed class ConfigurationInForceTests(DefaultHostFixture fixture) : IClassFixture<DefaultHostFixture>
{
    private const string Key = "Passwords:WorkFactor";
    private const string Factor = "7";
    private const string Hidden = "Segredo, valor oculto";

    private static readonly string[] HiddenAndDated = ["MasterKey:File", "MasterKey:LabelsFile", "MasterKey:EpochsFile", "Custody:Holder", "Custody:LastRecoveryTest"];

    /// <summary>The least work factor a real installation accepts (decision 0047); the others here are demonstrations.</summary>
    private const int RealInstallationFloor = 600_000;

    [DatabaseFact]
    public async Task ConfigurationInForceShowsTheKeyWithTheValueAndOriginThatWon()
    {
        var page = await ConfigurationPage.ReadAsync(fixture.Host, TestContext.Current.CancellationToken);

        Assert.Equal(new ConfigurationRow(fixture.Host.Address.GetLeftPart(UriPartial.Authority), ConfigurationPage.FromArgument), ConfigurationPage.RowOf(page, "Host:Urls"));
    }

    [DatabaseFact]
    public async Task OptionalKeyNoSourceWritesIsShownWithoutAValue()
    {
        var page = await ConfigurationPage.ReadAsync(fixture.Host, TestContext.Current.CancellationToken);

        Assert.Equal(new ConfigurationRow("Sem valor", "Padrão do sistema"), ConfigurationPage.RowOf(page, "Host:LogFile"));
    }

    [DatabaseFact]
    public async Task ConfigurationInForceShowsTheFakeKindWithItsOrigin()
    {
        var page = await ConfigurationPage.ReadAsync(fixture.Host, TestContext.Current.CancellationToken);

        Assert.Equal(new ConfigurationRow("fake", ConfigurationPage.FromArgument), ConfigurationPage.RowOf(page, "Recognizer:Kind"));
    }

    [DatabaseFact]
    public async Task FactorGivenAsAnArgumentIsShownWithTheValueAndTheArgumentAsOrigin()
    {
        var setup = new HostSetup
        {
            Arguments = [$"--{Key}={Factor}"],
            WorkFactor = int.Parse(Factor, System.Globalization.CultureInfo.InvariantCulture),
            Function = PersonFunctions.Administration,
        };
        var shown = await ShownAsync(setup);

        Assert.Equal(new ConfigurationRow(Factor, ConfigurationPage.FromArgument), shown);
    }

    [DatabaseFact]
    public async Task FactorGivenInTheEnvironmentIsShownWithTheValueAndTheEnvironmentAsOrigin()
    {
        var setup = new HostSetup
        {
            Function = PersonFunctions.Administration,
            Omit = [Key],
            Environment = new Dictionary<string, string> { ["CDG_Passwords__WorkFactor"] = Factor },
            WorkFactor = int.Parse(Factor, System.Globalization.CultureInfo.InvariantCulture),
        };

        var shown = await ShownAsync(setup);

        Assert.Equal(new ConfigurationRow(Factor, "Variável de ambiente"), shown);
    }

    [DatabaseFact]
    public async Task FactorGivenInTheSettingsFileIsShownWithTheValueAndTheFileAsOrigin()
    {
        var setup = new HostSetup
        {
            Function = PersonFunctions.Administration,
            Omit = [Key],
            SettingsJson = /*lang=json*/ $$"""{ "Passwords": { "WorkFactor": "{{Factor}}" } }""",
            WorkFactor = int.Parse(Factor, System.Globalization.CultureInfo.InvariantCulture),
        };

        var shown = await ShownAsync(setup);

        Assert.Equal(new ConfigurationRow(Factor, "Arquivo de configuração"), shown);
    }

    [DatabaseFact]
    public async Task ArgumentWinsOverTheEnvironmentAndTheOriginSaysSo()
    {
        var setup = new HostSetup
        {
            Function = PersonFunctions.Administration,
            Arguments = [$"--{Key}={Factor}"],
            Environment = new Dictionary<string, string> { ["CDG_Passwords__WorkFactor"] = "3" },
            WorkFactor = int.Parse(Factor, System.Globalization.CultureInfo.InvariantCulture),
        };

        var shown = await ShownAsync(setup);

        Assert.Equal(new ConfigurationRow(Factor, ConfigurationPage.FromArgument), shown);
    }

    [DatabaseFact]
    public async Task ConfigurationOfARealInstallationHidesThePathsAndTheHolderAndShowsTheDate()
    {
        var setup = new HostSetup
        {
            Function = PersonFunctions.Administration,
            Arguments = ["--Installation:Kind=real", "--Custody:LastRecoveryTest=2026-10-01", "--Custody:Holder=PESSOA_1"],
            WorkFactor = RealInstallationFloor,
        };
        await using var host = await AuthenticatedHost.StartAsync(setup, TestContext.Current.CancellationToken);

        var page = await ConfigurationPage.ReadAsync(host, TestContext.Current.CancellationToken);

        Assert.Equal(
            [Hidden, Hidden, Hidden, Hidden, "2026-10-01"],
            HiddenAndDated.Select(key => ConfigurationPage.RowOf(page, key).Value));
        Assert.DoesNotContain(Support.Custody.CustodyFiles.Shared.Directory, page, StringComparison.Ordinal);
        Assert.DoesNotContain("PESSOA_1", page, StringComparison.Ordinal);
    }

    private static async Task<ConfigurationRow> ShownAsync(HostSetup setup)
    {
        await using var host = await AuthenticatedHost.StartAsync(setup, TestContext.Current.CancellationToken);

        return ConfigurationPage.RowOf(await ConfigurationPage.ReadAsync(host, TestContext.Current.CancellationToken), Key);
    }
}
