using Core.Host.Tests;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The ports the hosts of these tests listen on: each is claimed for the test process and is not one the system hands out to a bind on port 0
/// or to an outgoing connection, so two hosts started side by side are never given the same one and enter each other.
/// </summary>
public sealed class HostPortClaimTests
{
    private const int LowestUnprivilegedPort = 1024;
    private const int LowestEphemeralPort = 32768;
    private static readonly string ClaimsDirectory = Path.Combine(Path.GetTempPath(), "cdg-test-host-ports");

    [Fact]
    public void PortsClaimedInOneProcessAreNeverTheSameWhileHeld()
    {
        var ports = Enumerable.Range(0, 50).Select(_ => HostPort.Claim()).ToList();

        Assert.Equal(ports.Count, ports.Distinct().Count());
    }

    [Fact]
    public void ClaimedPortStaysHeldAgainstAnyOtherClaimant()
    {
        var port = HostPort.Claim();

        _ = Assert.ThrowsAny<IOException>(() => HoldClaimOf(port));
    }

    [Fact]
    public void ClaimedPortIsBetweenThePrivilegedPortsAndTheRangeTheSystemHandsOutForPortZero()
    {
        var port = HostPort.Claim();

        Assert.InRange(port, LowestUnprivilegedPort, LowestEphemeralPort - 1);
    }

    /// <summary>Opens the claim file of the port without sharing it, as another test process would, and lets it go at once.</summary>
    private static void HoldClaimOf(int port)
    {
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None, Options = FileOptions.DeleteOnClose };
        new FileStream(Path.Combine(ClaimsDirectory, $"{port}.claim"), options).Dispose();
    }
}
