using System.Text.RegularExpressions;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The review of a sample in the pattern of decision 0058 (issue 889): a title of up to five words, no explaining paragraph, the state of a decided batch as a mark and who decided and when
/// folded, no section in a box, one action in front, and no danger on the page: the links of each item only open the confirmation, and the rejection there is what is not undone, since it
/// removes the items of the batch (phase 3, contratos.md, "Reprovação → remoção").
/// </summary>
public sealed class SampleReviewScreenPatternTests
{
    private const string Action = "/lotes/7/revisao";

    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 1)]
    public async Task TheReviewHasAShortTitleNoLeadNoBoxAndTheApprovalAloneIsPrimary(int reviewed, int primaries)
    {
        var page = await ReviewAsync(Drawn(reviewed));

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.HasNoLead(page);
        ScreenPattern.IsFolded(page, "Um dado pessoal em qualquer item reprova o lote inteiro.");
        ScreenPattern.IsFolded(page, "A aprovação fica registrada com a amostra, quem aprovou e quando.");
        Assert.Equal(0, ScreenPattern.Panels(page));
        Assert.Equal(primaries, Regex.Count(page, "button--primary", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(primaries, Regex.Count(page, "id=\"aprovar\" class=\"button button--primary\"", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.DoesNotContain("button--danger", page, StringComparison.Ordinal);
        Assert.Contains("<section aria-labelledby=\"item-1-titulo\">", page, StringComparison.Ordinal);
        Assert.Equal("Em revisão", ScreenPattern.StatusOf(page));
    }

    [Theory]
    [InlineData(SampleReviewScreen.DrawnMark)]
    [InlineData(SampleReviewScreen.MarkedMark)]
    [InlineData(SampleReviewScreen.RepeatedMark)]
    [InlineData(SampleReviewScreen.RefusedMark)]
    [InlineData(SampleReviewScreen.NoTextMark)]
    [InlineData(SampleReviewScreen.WithheldMark)]
    public async Task EveryResultOfAStepSaysOneShortSentence(string result)
    {
        var page = await ScreenPattern.RenderAsync(typeof(SampleReviewScreen), new Dictionary<string, object?> { ["Sample"] = Drawn(1), ["Action"] = Action, ["Result"] = result });

        Assert.Contains("class=\"notice", page, StringComparison.Ordinal);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
    }

    [Fact]
    public async Task TheApprovalComesBeforeTheItems()
    {
        var page = await ReviewAsync(Drawn(3));

        Assert.InRange(page.IndexOf("id=\"aprovar\"", StringComparison.Ordinal), 0, page.IndexOf("item-1-titulo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WhileItemsRemainTheNextMarkComesBeforeTheConclusion()
    {
        var page = await ReviewAsync(Drawn(0));

        Assert.InRange(page.IndexOf("id=\"revisado-1\"", StringComparison.Ordinal), 0, page.IndexOf("amostra-conclusao-titulo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADecidedBatchIsAMarkAndWhoDecidedAndWhenIsFolded()
    {
        var approved = await ReviewAsync(Drawn(3) with { Approved = new("zqx-curadora", At, "amostra-7-1") });
        var rejected = await ReviewAsync(Drawn(1) with { Rejected = new("zqx-curadora", At, 1, "documento") });

        Assert.Equal("Aprovado", ScreenPattern.StatusOf(approved));
        Assert.Equal("Reprovado", ScreenPattern.StatusOf(rejected));
        ScreenPattern.IsFoldedUnder(approved, "Quem decidiu e quando", "Lote aprovado por zqx-curadora em");
        ScreenPattern.IsFoldedUnder(rejected, "Quem decidiu e quando", "Lote reprovado por zqx-curadora em");
        Assert.DoesNotContain("class=\"notice", approved, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"notice", rejected, StringComparison.Ordinal);
        Assert.InRange(rejected.IndexOf("amostra-conclusao-titulo", StringComparison.Ordinal), 0, rejected.IndexOf("item-1-titulo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheRefusalLinksOfAnItemOnlyOpenTheConfirmationAndAreNotADanger()
    {
        var withoutText = await ReviewAsync(Drawn(0) with { Items = [new(1, null, false), new(2, "zqx-texto-2", false)] });
        var withheld = await ReviewAsync(Drawn(0) with { Items = [new(1, null, false) { Withheld = true }, new(2, "zqx-texto-2", false)] });

        Assert.Contains("id=\"recusar-1\"", withoutText, StringComparison.Ordinal);
        Assert.Contains("id=\"retido-1\"", withheld, StringComparison.Ordinal);
        Assert.DoesNotContain("button--danger", withoutText, StringComparison.Ordinal);
        Assert.DoesNotContain("button--danger", withheld, StringComparison.Ordinal);
        Assert.All([withoutText, withheld], page => Assert.Equal(
            Regex.Count(page, "id=\"aprovar\" class=\"button button--primary\""), Regex.Count(page, "button--primary")));
    }

    private static SampleReviewScreen.Drawn Drawn(int reviewed) => new(
        7,
        "zqx-dominio",
        3,
        [new(1, "zqx-texto-1", reviewed >= 1), new(2, "zqx-texto-2", reviewed >= 2), new(3, "zqx-texto-3", reviewed >= 3)],
        null);

    private static Task<string> ReviewAsync(SampleReviewScreen.Drawn sample) =>
        ScreenPattern.RenderAsync(typeof(SampleReviewScreen), new Dictionary<string, object?> { ["Sample"] = sample, ["Action"] = Action });
}
