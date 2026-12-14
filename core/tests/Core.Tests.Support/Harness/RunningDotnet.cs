using System.Runtime.InteropServices;

namespace Core.Tests.Support.Harness;

/// <summary>The <c>dotnet</c> that runs the tests, named by its full path, so a test that starts it does not depend on the search path.</summary>
public static class RunningDotnet
{
    /// <summary>The full path of the executable, three folders above the runtime in use.</summary>
    public static string Path { get; } = System.IO.Path.GetFullPath(System.IO.Path.Combine(
        RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
}
