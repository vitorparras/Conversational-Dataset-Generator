namespace Core.Tests.Support.Harness;

/// <summary>What a host started by a test does not inherit from the process that runs the tests.</summary>
public static class HostEnvironment
{
    /// <summary>
    /// Where a mutation run collects which tests reach which code, which the host built beside the tests would write to, holding back the coverage of the test process until it
    /// times out; and where the lock of tools/dev/machine_lock.py lives, a variable of the prefix the host's closed configuration owns, which it refuses as unknown.
    /// </summary>
    private static readonly string[] Inherited = ["STRYKER_COVERAGE_FILE", "STRYKER_COVERAGE_EPOCH_FILE", "CDG_MACHINE_LOCK"];

    /// <summary>Takes out of the environment of the host what it must not inherit.</summary>
    /// <param name="environment">The environment the host is started with.</param>
    public static void Clean(IDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        foreach (var name in Inherited)
        {
            _ = environment.Remove(name);
        }
    }
}
