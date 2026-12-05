using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>The host of the screens of the chain with the chain intact, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class IntactChainHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host with the chain intact was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(ChainCase.Parts(broken: false, sealFailed: false, CancellationToken.None), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}

/// <summary>The host of the screens of the chain with the second event changed outside the system, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class BrokenChainHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host with the broken chain was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(ChainCase.Parts(broken: true, sealFailed: false, CancellationToken.None), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}

/// <summary>The host of the screens of the chain with the chain intact and the failure of the seal of this installation on record after it, started once for the tests of a class.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class SealFailedChainHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host with the failure of the seal was not started.");

    public async ValueTask InitializeAsync() =>
        host = await ScreenHost.StartAsync(ChainCase.Parts(broken: false, sealFailed: true, CancellationToken.None), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
