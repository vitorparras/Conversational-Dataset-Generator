using Core.Host.Endpoints;
using Core.Host.Submissions;
using Core.Persistence.Domains;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The body of the sending on the screen is bounded before a byte of it is read: the most bytes of a file, a margin of 64 KiB for the fields and the boundaries,
/// and the 32 MiB the page tolerates past them, so a file a little too large reaches the gate and is recorded as a rejected batch.
/// </summary>
public sealed class SubmissionBodyLimitTests
{
    private const long MaxBytes = 1_000_000;

    [Fact]
    public async Task TheSendingBoundsTheBodyByTheMostBytesTheMarginAndTheExcessBeforeReadingIt()
    {
        var sessions = new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System);
        await using var services = new ServiceCollection().AddSingleton(sessions).BuildServiceProvider();
        await using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=zqx;Username=zqx;Password=zqx;Timeout=2");
        var limit = new Limit();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(limit);
        context.Request.Method = "POST";
        context.Request.Headers.Cookie = $"{SessionCookie.Name}={sessions.Open(personId: 1)}";
        var holder = new SubmissionServiceHolder(MaxBytes, _ => Task.FromResult<SubmissionServiceHolder.Loaded?>(null));

        _ = await BatchSubmissionPage.SubmitAsync(context, holder, new DomainListing(source));

        Assert.Equal(MaxBytes + (64 * 1024) + (32L * 1024 * 1024), limit.MaxRequestBodySize);
    }

    private sealed class Limit : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; }
    }
}
