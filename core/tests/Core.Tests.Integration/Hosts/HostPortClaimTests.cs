using System.Diagnostics.CodeAnalysis;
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

    [Fact]
    public void PortsClaimedInOneProcessAreNeverTheSameWhileHeld()
    {
        var ports = Enumerable.Range(0, 50).Select(_ => HostPort.Claim()).ToList();

        Assert.Equal(ports.Count, ports.Distinct().Count());
    }

    [Fact]
    [SuppressMessage("Critical Code Smell", "S1215", Justification = "The collection is the event under test: a claim the process does not keep is closed by it.")]
    public void ClaimedPortStaysHeldAgainstAnyOtherClaimant()
    {
        var port = HostPort.Claim();
        GC.Collect();
        GC.WaitForPendingFinalizers();

        _ = Assert.ThrowsAny<IOException>(() => HoldClaimOf(port));
    }

    [Fact]
    public void AClaimantRefusedLeavesTheClaimHeldForTheNextOne()
    {
        var port = HostPort.Claim();

        var refusals = Enumerable.Range(0, 2).Select(_ => Record.Exception(() => HoldClaimOf(port))).ToList();

        Assert.All(refusals, refusal => Assert.IsAssignableFrom<IOException>(refusal));
    }

    [Fact]
    public void TheRangeOfTheClaimsIsBetweenThePrivilegedPortsAndTheRangeTheSystemHandsOutForPortZero() =>
        Assert.All([HostPort.First, HostPort.Last], end => Assert.InRange(end, LowestUnprivilegedPort, LowestEphemeralPort - 1));

    [Fact]
    public void EveryClaimedPortIsInTheRangeOfTheClaims()
    {
        var ports = Enumerable.Range(0, 50).Select(_ => HostPort.Claim()).ToList();

        Assert.All(ports, port => Assert.InRange(port, HostPort.First, HostPort.Last));
    }

    /// <summary>Opens the claim file of the port without sharing it, as another test process would, and lets it go at once.</summary>
    private static void HoldClaimOf(int port)
    {
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None, Options = FileOptions.DeleteOnClose };
        new FileStream(Path.Combine(HostPort.ClaimsDirectory, $"{port}.claim"), options).Dispose();
    }
}
