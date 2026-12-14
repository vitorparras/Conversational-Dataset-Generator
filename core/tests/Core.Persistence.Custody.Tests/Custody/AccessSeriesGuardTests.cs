using Core.Persistence.Custody;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The page of the audit refuses, before any connection, a filter that is missing or asks for a page out of bounds (#1308): no skip below zero nor above a million, and no take
/// below one nor above 101, each by its own part of the filter. The source points at a port nobody listens on, so a guard that let the page through would not be refused for its bounds.
/// </summary>
public sealed class AccessSeriesGuardTests : IAsyncDisposable
{
    private static readonly AccessFilter Day = new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));

    private readonly NpgsqlDataSource unreached = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SeriesWithoutASourceIsRefused() =>
        Assert.Equal("dataSource", Assert.Throws<ArgumentNullException>(() => new AccessSeries(null!)).ParamName);

    [Fact]
    public async Task PageWithoutAFilterIsRefused() =>
        Assert.Equal("filter", (await Assert.ThrowsAsync<ArgumentNullException>(() => new AccessSeries(unreached).PageAsync(null!, Token))).ParamName);

    [Theory]
    [InlineData(-1, 50, "filter.Skip")]
    [InlineData(1_000_001, 50, "filter.Skip")]
    [InlineData(0, 0, "filter.Take")]
    [InlineData(0, 102, "filter.Take")]
    public async Task PageOutOfBoundsIsRefusedByThePartOfTheFilterAtFault(int skip, int take, string part)
    {
        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new AccessSeries(unreached).PageAsync(Day with { Skip = skip, Take = take }, Token));

        Assert.Equal(part, refused.ParamName);
    }

    public ValueTask DisposeAsync() => unreached.DisposeAsync();
}
