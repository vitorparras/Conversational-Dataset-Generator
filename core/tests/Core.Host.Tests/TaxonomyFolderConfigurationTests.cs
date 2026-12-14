using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;

namespace Core.Host.Tests;

/// <summary>
/// The serving host does not start without the folder of the taxonomies (issue 120): the key absent or a path that is not absolute is refused naming the key, and a domain of the
/// database without its file is refused at the start naming the domain and the key.
/// </summary>
public sealed class TaxonomyFolderConfigurationTests
{
    [Fact]
    public async Task HostWithoutTheFolderEndsWithTheRefusalCodeAndNamesTheKey()
    {
        var exit = await RunWithAsync();

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Taxonomy:Folder'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("não tem valor padrão", exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FolderThatIsNotAnAbsolutePathIsRefusedNamingTheKeyAndTheValue()
    {
        var exit = await RunWithAsync("--Taxonomy:Folder=zqx-taxonomia");

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Taxonomy:Folder'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("'zqx-taxonomia'", exit.Error, StringComparison.Ordinal);
    }

    [Trait("Category", "Database")]
    [DatabaseFact]
    public async Task DomainOfTheDatabaseWithoutItsFileRefusesTheStartNamingIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync("INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-c')");
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { Environment = MigratedDatabase.VariablesOf(database), DeclaresSmallSliceLimits = false };
        installation = installation with { Arguments = [.. installation.Arguments, "--Metrics:SmallSliceLimits=zqx-domain-a=5,zqx-domain-c=5"] };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, cancellationToken);

        Assert.Equal((int)ExitCode.StartupCheckFailed, exit.Code);
        Assert.Contains("nenhum domínio sobe: domínio 'zqx-domain-c', arquivo 'zqx-domain-c.json': arquivo ausente", exit.Error, StringComparison.Ordinal);
        Assert.Contains("origem esperada: Taxonomy:Folder", exit.Error, StringComparison.Ordinal);
    }

    private static Task<HostExit> RunWithAsync(params string[] arguments)
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { DeclaresTaxonomyFolder = false };
        installation = installation with { Arguments = [.. installation.Arguments, .. arguments] };
        return HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);
    }
}
