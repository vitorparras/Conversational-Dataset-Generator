using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// An instant on a screen is written in universal time whatever the zone of the server, so each test runs in a zone that is not universal: the variable sets it on the runner, and a
/// system that does not read the variable keeps its own. No other test runs meanwhile, since the zone is of the whole process.
/// </summary>
[CollectionDefinition(Zone, DisableParallelization = true)]
[Collection(Zone)]
public sealed class MomentTests : IDisposable
{
    private const string Zone = "zone of the process";
    private const string Variable = "TZ";

    private readonly string? before = Environment.GetEnvironmentVariable(Variable);

    public MomentTests() => Set("America/Sao_Paulo");

    [Fact]
    public async Task InstantIsWrittenInUniversalTimeWhateverTheZoneOfTheServer()
    {
        var instant = new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3));
        Assert.NotEqual(TimeSpan.Zero, TimeZoneInfo.Local.GetUtcOffset(instant));

        var page = await ScreenPattern.RenderAsync(typeof(Moment), new Dictionary<string, object?> { [nameof(Moment.At)] = instant });

        Assert.Equal("<time datetime=\"2026-12-01T22:30:00.0000000-03:00\">02/12/2026\u00A0às\u00A001:30\u00A0UTC</time>", page);
    }

    public void Dispose() => Set(before);

    private static void Set(string? zone)
    {
        Environment.SetEnvironmentVariable(Variable, zone);
        TimeZoneInfo.ClearCachedData();
    }
}
