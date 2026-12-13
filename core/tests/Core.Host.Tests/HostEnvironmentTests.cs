using Core.Tests.Support.Harness;

namespace Core.Host.Tests;

/// <summary>A host started by a test inherits neither the files of a mutation run nor the lock of the machine, and keeps every other variable it is given.</summary>
public sealed class HostEnvironmentTests
{
    [Fact]
    public void HostInheritsNeitherTheMutationFilesNorTheMachineLockAndKeepsTheRest()
    {
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["STRYKER_COVERAGE_FILE"] = "zqx-cobertura",
            ["STRYKER_COVERAGE_EPOCH_FILE"] = "zqx-epoca",
            ["CDG_MACHINE_LOCK"] = "zqx-trava",
            ["CDG_Database__Host"] = "zqx-banco",
            ["DOTNET_ENVIRONMENT"] = "Development",
        };

        HostEnvironment.Clean(environment);

        Assert.Equal(["CDG_Database__Host", "DOTNET_ENVIRONMENT"], environment.Keys.Order(StringComparer.Ordinal));
    }
}
