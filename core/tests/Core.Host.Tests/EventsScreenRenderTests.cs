using Core.Host.Screens;
using Core.Persistence.Custody;

namespace Core.Host.Tests;

/// <summary>What the screen of the events says of an event it is given.</summary>
public sealed class EventsScreenRenderTests
{
    [Fact]
    public async Task LookupOfACodeSaysWhichCodeOfWhichCampaign()
    {
        var lookup = new AccessEvent(
            new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), "zqx-curadora", "zqx-domain-a", CustodyStep.CampaignLabelRead, CustodyReason.AdministrativeAct, new CustodyItem(CustodyItemKind.Campaign, 7))
        {
            Label = "ZQX-234",
        };

        var page = await ScreenPattern.DocumentAsync(typeof(EventsScreen), new Dictionary<string, object?> { [nameof(EventsScreen.Rows)] = new[] { lookup } });

        var said = Assert.Single(page.QuerySelectorAll("tbody td"), cell => cell.TextContent.Contains("ZQX-234", StringComparison.Ordinal)).TextContent;
        Assert.Contains("7", said, StringComparison.Ordinal);
    }
}
