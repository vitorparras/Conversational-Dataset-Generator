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

    [Theory]
    [InlineData(EventsScreen.Problem.None, false)]
    [InlineData(EventsScreen.Problem.Start, true)]
    [InlineData(EventsScreen.Problem.End, true)]
    [InlineData(EventsScreen.Problem.Reversed, true)]
    public async Task FilterIsOpenWhenOneOfItsDaysIsRefused(EventsScreen.Problem error, bool open)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(EventsScreen), new Dictionary<string, object?> { [nameof(EventsScreen.Error)] = error });

        Assert.Equal(open, page.GetElementById("filtro")!.HasAttribute("open"));
    }

    [Fact]
    public async Task ReadingOfWhoReceivesAnExportSaysWhichRequest()
    {
        var reading = new AccessEvent(
            new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero), "zqx-curadora", "zqx-domain-a", CustodyStep.ExportRequestRead, CustodyReason.AdministrativeAct, new CustodyItem(CustodyItemKind.ExportRequest, 41));

        var page = await ScreenPattern.DocumentAsync(typeof(EventsScreen), new Dictionary<string, object?> { [nameof(EventsScreen.Rows)] = new[] { reading } });

        Assert.Contains(page.QuerySelectorAll("tbody td"), cell => cell.TextContent.Contains("Leu quem recebe e o contrato do pedido de exportação 41", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(CustodyStep.ExportRequested, "Fez o pedido")]
    [InlineData(CustodyStep.ExportApproved, "Aprovou")]
    [InlineData(CustodyStep.ExportRefused, "Recusou")]
    [InlineData(CustodyStep.ExportProduced, "Produziu")]
    [InlineData(CustodyStep.ExportBlocked, "Parou na conferência")]
    [InlineData(CustodyStep.ExportReleased, "Liberou um achado")]
    [InlineData(CustodyStep.ExportDelivered, "Retirou")]
    public async Task ActOnAnExportSaysWhatWasDoneToWhichRequest(CustodyStep step, string said)
    {
        var act = new AccessEvent(
            new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero), "zqx-curadora", "zqx-domain-a", step, CustodyReason.AdministrativeAct, new CustodyItem(CustodyItemKind.ExportRequest, 41));

        var page = await ScreenPattern.DocumentAsync(typeof(EventsScreen), new Dictionary<string, object?> { [nameof(EventsScreen.Rows)] = new[] { act } });

        var line = Assert.Single(page.QuerySelectorAll("tbody td"), cell => cell.TextContent.Contains("pedido de exportação 41", StringComparison.Ordinal)).TextContent.Trim();
        Assert.StartsWith(said, line, StringComparison.Ordinal);
    }
}
