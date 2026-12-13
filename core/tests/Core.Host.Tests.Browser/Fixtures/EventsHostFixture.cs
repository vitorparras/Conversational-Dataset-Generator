namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>The host of the screen of the events of access, shared by the tests of one class.</summary>
public sealed class EventsHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the events was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(EventsCase.Parts, CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
