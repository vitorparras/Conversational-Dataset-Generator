namespace Core.Export.Tests;

/// <summary>The rule of what leaves reaches no network and no database, not even by what the platform itself brings.</summary>
public sealed class ExportIsolationTests
{
    [Fact]
    public void ModuleCallsNothingOfTheNetworkNorOfADatabase() =>
        Assert.DoesNotContain(
            typeof(ExportRule).Assembly.GetReferencedAssemblies(),
            reached => reached.Name!.StartsWith("System.Net", StringComparison.Ordinal) || reached.Name.StartsWith("System.Data", StringComparison.Ordinal));
}
