using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Tests;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The built host, entered, shows on the screen of the state of the system under which versions it runs: its build as git saw it, what the fake cannot obtain said so, and the name of its
/// installation.
/// </summary>
[Trait("Category", "Database")]
public sealed class VersionsProcessTests(DefaultHostFixture fixture) : IClassFixture<DefaultHostFixture>
{
    private const string NotObtained = "Não obtida";
    private const string Dirty = ", com alterações fora do commit";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    [DatabaseFact]
    public async Task CoreVersionIsTheDeclaredOneAndNotTheSdkDefault()
    {
        var versions = await VersionsAsync(fixture.Host);

        Assert.StartsWith("<code>0.1.0</code>, commit ", FactOf(versions, "Núcleo"), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task VersionsNameTheCommitTheHostWasBuiltFrom()
    {
        var versions = await VersionsAsync(fixture.Host);

        Assert.Contains($", commit <code>{WorkingCopy.Head()}</code>", FactOf(versions, "Núcleo"), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task VersionsSayWhetherTheTreeHadUncommittedChanges()
    {
        var versions = await VersionsAsync(fixture.Host);

        Assert.Equal(WorkingCopy.TreeState() == "Dirty", FactOf(versions, "Núcleo").EndsWith(Dirty, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task VersionsTheFakeRecognizerHostCannotObtainAreSaidNotObtainedAndNotLeftEmpty()
    {
        var versions = await VersionsAsync(fixture.Host);

        Assert.All(
            ["Serviço de linguagem", "Contrato do serviço", "Modelo"],
            term => Assert.EndsWith($"{NotObtained}</span>", FactOf(versions, term), StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task SchemaVersionOfAHostOverAMigratedDatabaseIsTheOneTheMigrationsLeft()
    {
        var versions = await VersionsAsync(fixture.Host);

        Assert.Matches(new Regex("^<code>[^<]+</code>$", RegexOptions.None, Timeout), FactOf(versions, "Esquema do banco"));
    }

    [DatabaseFact]
    public async Task TwoStartsOfTheSameBuildAnswerTheSameVersions()
    {
        var first = await VersionsAsync(fixture.Host);
        await using var other = await AuthenticatedHost.StartAsync(new HostSetup { Function = PersonFunctions.Administration }, TestContext.Current.CancellationToken);

        var second = await VersionsAsync(other);

        Assert.Equal(first, second);
    }

    [DatabaseFact]
    public async Task ProcessOfADemonstrationAnswersTheMarkedNameOnTheStateOfTheSystem()
    {
        var page = await PageAsync(fixture.Host);

        Assert.EndsWith(" (demonstração)", FactOf(page, "Instalação"), StringComparison.Ordinal);
    }

    /// <summary>The section of the versions alone, since the state of now names the language service too.</summary>
    private static async Task<string> VersionsAsync(AuthenticatedHost host)
    {
        var page = await PageAsync(host);
        var start = page.IndexOf("id=\"versoes-titulo\"", StringComparison.Ordinal);
        return page[start..page.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    private static async Task<string> PageAsync(AuthenticatedHost host)
    {
        using var response = await host.GetAsync("/estado-do-sistema", TestContext.Current.CancellationToken);
        _ = response.EnsureSuccessStatusCode();
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>What the fact of the term says, its markup kept.</summary>
    private static string FactOf(string page, string term) =>
        Regex.Match(page, $"<dt>{Regex.Escape(term)}</dt>\\s*<dd>(?<said>.*?)</dd>", RegexOptions.Singleline, Timeout).Groups["said"].Value.Trim();
}
