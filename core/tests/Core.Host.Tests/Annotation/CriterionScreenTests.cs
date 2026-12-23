using AngleSharp.Html.Dom;
using Core.Host.Screens;
using Core.Persistence.Content.Criteria;

namespace Core.Host.Tests.Annotation;

/// <summary>The form of a decision of criterion rendered as the server renders it, before any route: how the list of what can be replaced names each decision, and what a refusal says and keeps.</summary>
public sealed class CriterionScreenTests
{
    private static readonly DateTimeOffset Decided = new(2026, 12, 1, 22, 30, 0, TimeSpan.Zero);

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
            [nameof(CriterionScreen.InForce)] = new[] { new CriterionDecision(7, Decided, opening + rest, "zqx-decisao", "zqx-razao") },
        });

        Assert.Equal($"Decisão 0007 · {opening}{shown}", page.QuerySelector("option[value='7']")?.TextContent);
    }

    [Theory]
    [InlineData(CriterionScreen.Problem.NotRecorded, "a decisão não pôde ser gravada")]
    [InlineData(CriterionScreen.Problem.NotCuration, "você já não é da Curadoria do acervo neste domínio")]
    public async Task RefusalWithNoDecisionReadSaysWhyAndKeepsTheChoiceByItsNumber(CriterionScreen.Problem refused, string said)
    {
        var page = await RefusedAsync(refused, replaces: 7);

        Assert.Contains(said, page.QuerySelector("[role='alert']")?.TextContent, StringComparison.Ordinal);
        Assert.Equal("Decisão 0007", page.QuerySelector("option[value='7'][selected]")?.TextContent);
    }

    [Theory]
    [InlineData(CriterionScreen.Problem.NotInForce, 7)]
    [InlineData(CriterionScreen.Problem.NotRecorded, 0)]
    [InlineData(CriterionScreen.Problem.NotRecorded, null)]
    public async Task ChoiceThatCannotBeMadeIsNotOffered(CriterionScreen.Problem refused, int? replaces)
    {
        var page = await RefusedAsync(refused, replaces);

        Assert.Equal("Nenhuma", Assert.Single(page.QuerySelectorAll("option")).TextContent);
    }

    [Fact]
    public async Task ChoiceThatWasReadIsOfferedOnce()
    {
        var page = await RefusedAsync(CriterionScreen.Problem.NotRecorded, 7, new CriterionDecision(7, Decided, "zqx-pergunta", "zqx-decisao", "zqx-razao"));

        Assert.Equal("Decisão 0007 · zqx-pergunta", Assert.Single(page.QuerySelectorAll("option[value='7']")).TextContent);
    }

    [Fact]
    public async Task DecisionAlreadyInForceSaysNothingWasWrittenAgain()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(CriterionScreen), new Dictionary<string, object?>
        {
            [nameof(CriterionScreen.Draft)] = new CriterionDraft(null, null, null),
            [nameof(CriterionScreen.Refused)] = CriterionScreen.Problem.None,
            [nameof(CriterionScreen.InForce)] = Array.Empty<CriterionDecision>(),
            [nameof(CriterionScreen.AlreadyRecorded)] = true,
        });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.Contains(CriterionScreen.AlreadyInForce, notice.TextContent, StringComparison.Ordinal);
    }

    private static Task<IHtmlDocument> RefusedAsync(CriterionScreen.Problem refused, long? replaces, params CriterionDecision[] inForce) =>
        ScreenPattern.DocumentAsync(typeof(CriterionScreen), new Dictionary<string, object?>
        {
            [nameof(CriterionScreen.Draft)] = new CriterionDraft("zqx-pergunta", "zqx-decisao", "zqx-razao", replaces),
            [nameof(CriterionScreen.Refused)] = refused,
            [nameof(CriterionScreen.InForce)] = inForce,
        });
}
