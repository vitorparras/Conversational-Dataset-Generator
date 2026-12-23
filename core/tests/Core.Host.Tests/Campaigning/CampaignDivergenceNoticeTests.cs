using System.Globalization;
using System.Net;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Campaigning;

/// <summary>A campaign that ends with every item decided and has none lacking a reading says, without a number, that a divergence left to resolve is what keeps it from its end.</summary>
public sealed class CampaignDivergenceNoticeTests
{
    private const string Pending = "<p>Ainda há divergência por resolver.</p>";
    private const string Left = "<span>havia divergência por resolver no encerramento</span>";

    private static readonly DateTimeOffset At = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1, null, true)]
    [InlineData(0, null, false)]
    [InlineData(1, "2026-12-31", false)]
    public async Task ClosingPageSaysWhenADivergenceKeepsTheEndFromBeingReached(int diverging, string? stopOn, bool said)
    {
        var open = Declared(stopOn) with { Progress = new CampaignProgress(3, 3 - diverging, diverging) };

        var page = await RenderAsync<CampaignCloseScreen>(new() { ["Open"] = open, ["Reached"] = open.ReachedStop(At) });

        Assert.Contains("<dd>0</dd>", page, StringComparison.Ordinal);
        Assert.Contains(diverging == 0 ? "<dd>atingido</dd>" : "<dd>não atingido</dd>", page, StringComparison.Ordinal);
        Assert.Equal(said, page.Contains(Pending, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, "nenhuma")]
    [InlineData(1, "1, que ainda se arbitra")]
    [InlineData(31, "31, que ainda se arbitram")]
    public async Task ClosingPageSaysHowManyDivergencesAreOpen(int diverging, string said)
    {
        var open = Declared(stopOn: null) with { Progress = new CampaignProgress(40, 40 - diverging, diverging) };

        var page = await RenderAsync<CampaignCloseScreen>(new() { ["Open"] = open, ["Reached"] = open.ReachedStop(At) });

        Assert.Matches($"<dt>Divergências abertas</dt>\\s*<dd>{said}</dd>", page);
    }

    [Fact]
    public async Task ClosingPageCountsTheDivergenceOfAnItemThatStillLacksAReading()
    {
        var open = Declared(stopOn: null) with { Progress = new CampaignProgress(5, 1, 3) { Lacking = 2 } };

        var page = await RenderAsync<CampaignCloseScreen>(new() { ["Open"] = open, ["Reached"] = open.ReachedStop(At) });

        Assert.Matches("<dt>Itens sem todas as leituras</dt>\\s*<dd>2</dd>", page);
        Assert.Matches("<dt>Divergências abertas</dt>\\s*<dd>3, que ainda se arbitram</dd>", page);
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, null, false)]
    [InlineData(true, "2026-12-31", false)]
    public async Task ClosedCampaignSaysWhenADivergenceKeptTheEndFromBeingReached(bool diverged, string? stopOn, bool said)
    {
        var closed = Declared(stopOn) with { ClosedAt = At, LackedAtClosing = 0, DivergedAtClosing = diverged, Progress = new CampaignProgress(3, 3) };

        var page = await RenderAsync<CampaignScreen>(new() { ["Latest"] = closed });

        Assert.Contains(diverged ? "critério não atingido" : "critério atingido", page, StringComparison.Ordinal);
        Assert.Equal(said, page.Contains(Left, StringComparison.Ordinal));
    }

    private static Campaign Declared(string? stopOn) =>
        new(1, 1, "zqx-1", new CampaignDeclaration { Form = "comment", FloorPercent = 70, StopOn = stopOn is null ? null : DateOnly.Parse(stopOn, CultureInfo.InvariantCulture) })
        {
            OpenedAt = At.AddDays(-1),
        };

    private static async Task<string> RenderAsync<TScreen>(Dictionary<string, object?> parameters)
        where TScreen : IComponent
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () => WebUtility.HtmlDecode((await renderer.RenderComponentAsync<TScreen>(ParameterView.FromDictionary(parameters))).ToHtmlString()));
    }
}
