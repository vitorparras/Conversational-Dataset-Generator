using System.Net;
using Core.Host.Tests;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The ports the hosts of these tests listen on: each is claimed for the test process and is not one the system hands out to a bind on port 0
/// or to an outgoing connection, so two hosts started side by side are never given the same one and enter each other.
/// </summary>
public sealed class HostPortClaimTests
{
    private const int LowestEphemeralPort = 32768;

    [Fact]
    public void PortsClaimedInOneProcessAreNeverTheSameWhileHeld()
    {
        var ports = Enumerable.Range(0, 50).Select(_ => HostPort.Claim()).ToList();

        Assert.Equal(ports.Count, ports.Distinct().Count());
    }

    [Fact]
    public void ClaimedPortIsBelowTheRangeTheSystemHandsOutForPortZero()
    {
        var port = HostPort.Claim();

        Assert.InRange(port, IPEndPoint.MinPort + 1, LowestEphemeralPort - 1);
    }
}
