using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// One page of a context of its own, so that no test sees the cookies or the storage of another; closed with the object, which then fails the test when the console of
/// the page logged an error or a script failed (a refusal of the policy of content among them). The line of the browser for an answer whose status was not a success is
/// not one: it reports the status the test asked the host for. Nor is the line for a request with no connection, in the one page whose test took it away.
/// </summary>
internal sealed class BrowserTab : IAsyncDisposable
{
    private const string StatusShown = "Failed to load resource: the server responded with a status of";
    private const string DisconnectedShown = "Failed to load resource: net::ERR_INTERNET_DISCONNECTED";

    private readonly IBrowserContext context;
    private readonly ConcurrentQueue<string> errors = new();

    private volatile bool disconnected;

    private BrowserTab(IBrowserContext context, IPage page)
    {
        this.context = context;
        Page = page;
        page.Console += (_, message) =>
        {
            if (message.Type == "error" && !message.Text.StartsWith(StatusShown, StringComparison.Ordinal) && !(disconnected && message.Text == DisconnectedShown))
            {
                errors.Enqueue(message.Text);
            }
        };
        page.PageError += (_, failure) => errors.Enqueue(failure);
    }

    public IPage Page { get; }

    public static async Task<BrowserTab> OpenAsync(IBrowser browser, Uri address)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions { Locale = "pt-BR", BaseURL = address.AbsoluteUri });
        try
        {
            return new BrowserTab(context, await context.NewPageAsync());
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }

    /// <summary>Takes the connection of the page away; only from here on the line of the browser for a request without one is no error of this page.</summary>
    public Task DisconnectAsync()
    {
        disconnected = true;
        return context.SetOfflineAsync(true);
    }

    /// <summary>Drops the first request to the address given, and no other, as a connection that fails and is back at once, which the page is not told of.</summary>
    public Task DropFirstAsync(string address) => DropAsync(address, new() { Times = 1 });

    /// <summary>Drops every request to the address given, as a connection that fails, until the test takes the route away.</summary>
    public Task DropAsync(string address, PageRouteOptions? options = null)
    {
        disconnected = true;
        return Page.RouteAsync(address, route => route.AbortAsync(RequestAbortErrorCode.InternetDisconnected), options);
    }

    /// <summary>Does what is given and waits until the draft it sends is dropped.</summary>
    public async Task RunAndWaitForTheDropAsync(Func<Task> act)
    {
        var dropped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Page.RequestFailed += (sender, request) =>
        {
            if (request.Method == "PUT")
            {
                _ = dropped.TrySetResult();
            }
        };
        await act();
        await dropped.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        Assert.True(errors.IsEmpty, $"The console of the page logged: {string.Join(" | ", errors)}");
    }
}
