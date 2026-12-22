using AngleSharp.Dom;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reversal;

namespace Core.Host.Tests;

/// <summary>The page that decides a request of reversal: what is decided comes first, and who asked for it is there for whoever looks for it.</summary>
public sealed class ReversalDecisionScreenTests
{
    [Fact]
    public async Task WhoAskedComesClosedAfterTheButtons()
    {
        var asked = new ListedReversal
        {
            Id = 1,
            ItemId = 2,
            Marker = "zqx-marcador",
            TermDays = 30,
            RequestedBy = 3,
            RequestedAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            State = ReversalState.Pending,
        };

        var page = await ScreenPattern.DocumentAsync(typeof(ReversalDecisionScreen), new Dictionary<string, object?>
        {
            [nameof(ReversalDecisionScreen.Request)] = asked,
            [nameof(ReversalDecisionScreen.Text)] = new ReversalJustification(ContentReadOutcome.Read, "zqx-motivo", "zqx-uso"),
            [nameof(ReversalDecisionScreen.Requester)] = "zqx-pessoa",
        });

        var who = Assert.Single(page.QuerySelectorAll("details"), one => one.TextContent.Contains("zqx-pessoa", StringComparison.Ordinal));
        Assert.False(who.HasAttribute("open"));
        Assert.All(["autorizar", "recusar"], button => Assert.True(page.GetElementById(button)!.CompareDocumentPosition(who).HasFlag(DocumentPositions.Following)));
    }
}
