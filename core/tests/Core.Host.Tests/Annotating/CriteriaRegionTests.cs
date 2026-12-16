using Core.Host.Screens;
using Core.Persistence.Content.Criteria;

namespace Core.Host.Tests.Annotating;

/// <summary>The decisions of criterion beside the form of the marking, rendered as the server renders them, before any route: when they were read and how many are in force.</summary>
public sealed class CriteriaRegionTests
{
    private static readonly DateTimeOffset Decided = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Read = new(2026, 12, 10, 15, 45, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "0 decisões")]
    [InlineData(1, "1 decisão")]
    [InlineData(2, "2 decisões")]
    public async Task SituationSaysWhenItWasReadAndHowManyAreInForce(int inForce, string counted)
    {
        var replaced = Decision(9) with { ReplacedBy = new CriterionReference(10, Decided) };
        IReadOnlyList<CriterionDecision> decisions = [.. Enumerable.Range(1, inForce).Select(id => Decision(id)), replaced];

        var page = await ScreenPattern.DocumentAsync(typeof(CriteriaRegion), new Dictionary<string, object?>
        {
            [nameof(CriteriaRegion.Shown)] = new CriteriaList.View(decisions, WithReplaced: true) { At = Read },
            [nameof(CriteriaRegion.Item)] = 1L,
        });

        Assert.Equal($"Em vigor em 10/12/2026\u00A0às\u00A015:45\u00A0UTC · {counted}", page.QuerySelector("h2 + .status > span")?.TextContent);
    }

    private static CriterionDecision Decision(long id) => new(id, Decided, "zqx-pergunta", "zqx-decisao", "zqx-razao");
}
