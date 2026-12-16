using Core.Host.Screens;
using Core.Persistence.Content.Criteria;

namespace Core.Host.Tests.Annotation;

/// <summary>The form of a decision of criterion rendered as the server renders it, before any route: how the list of what can be replaced names each decision.</summary>
public sealed class CriterionScreenTests
{
    private static readonly DateTimeOffset Moment = new(2026, 12, 1, 22, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(79, "\U0001F642 fim", "…")]
    [InlineData(78, "\U0001F642 fim", "\U0001F642…")]
    [InlineData(80, "", "")]
    [InlineData(80, "b", "…")]
    public async Task QuestionInTheListIsCutAfterEightyWithNoEmojiInHalf(int letters, string rest, string shown)
    {
        var opening = new string('a', letters);

        var page = await ScreenPattern.DocumentAsync(typeof(CriterionScreen), new Dictionary<string, object?>
        {
            [nameof(CriterionScreen.Draft)] = new CriterionDraft(null, null, null),
            [nameof(CriterionScreen.Refused)] = CriterionScreen.Problem.None,
            [nameof(CriterionScreen.InForce)] = new[] { new CriterionDecision(7, Moment, opening + rest, "zqx-decisao", "zqx-razao") },
        });

        Assert.Equal($"Decisão 0007 · {opening}{shown}", page.QuerySelector("option[value='7']")?.TextContent);
    }
}
