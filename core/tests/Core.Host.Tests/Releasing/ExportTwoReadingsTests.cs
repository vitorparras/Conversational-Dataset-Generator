using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Agreement;
using Core.Export;
using Core.Host.Releasing;
using Core.Host.Screens;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the screen of the request gives back to who compares two readings of it: only what the other screens of who curates already tell, never what a person answered.</summary>
public sealed class ExportTwoReadingsTests
{
    private const string OutsideTheVersion = "zqx-fora-da-versao";

    /// <summary>Limits that every reading of these tests meets.</summary>
    private static readonly ExportFloors Loose = new(1, 1, 9);

    private static readonly string[] Known = ["Saem", "Ficam fora", "Sem conteúdo disponível"];

    /// <summary>What a person may have answered of an item: each category, each reason not to decide, a label the version does not have.</summary>
    private static readonly Func<ExportItem, ExportItem>[] Answers =
    [
        item => item with { Categories = [A], Labels = [A] },
        item => item with { Categories = [B], Labels = [B] },
        item => item with { LeftOut = ReadinessItem.Neither },
        item => item with { LeftOut = ReadinessItem.Several },
    ];

    [Theory]
    [InlineData(2, 2)]
    [InlineData(9, 4)]
    public async Task EmptyingAnItemChangesOnlyTheCountsAlreadyKnown(int items, int perCategory)
    {
        var floors = new ExportFloors(items, perCategory, 9);

        foreach (var answer in Answers)
        {
            var (before, after) = (await PageAsync(View(With(0, answer), floors: floors)), await PageAsync(View(With(0, item => Emptied(answer(item))), floors: floors)));

            Assert.NotEqual(before.Body!.InnerHtml, after.Body!.InnerHtml);
            Assert.Equal(WithoutTheKnown(before), WithoutTheKnown(after));
        }
    }

    [Fact]
    public async Task LabelOutsideTheVersionIsNeitherNamedNorCounted()
    {
        static ExportItem Foreign(ExportItem item) => item with { Labels = [OutsideTheVersion] };
        var two = With(0, Foreign, With(1, Foreign));

        var (before, after) = (await PageAsync(View(two, floors: Loose)), await PageAsync(View(With(0, item => Emptied(item) with { Labels = [] }, two), floors: Loose)));

        Assert.Contains("Rótulo fora da versão", before.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(OutsideTheVersion, before.Body.TextContent, StringComparison.Ordinal);
        Assert.Equal(WithoutTheKnown(before), WithoutTheKnown(after));
    }

    // The third item is the only one stricter than the condition asked, so the box takes out that one alone.
    [Fact]
    public async Task LeavingTheStricterMaterialOutDoesNotTellWhatWasAnsweredOfIt()
    {
        foreach (var answer in Answers)
        {
            var (kept, left) = (await AskedAsync(answer, leavesOut: false), await AskedAsync(answer, leavesOut: true));

            Assert.Equal(kept.QuerySelector("details")!.InnerHtml, left.QuerySelector("details")!.InnerHtml);
            Assert.All([kept, left], page => Assert.All([A, B, "Não decidível", "Condição mais restrita"], word => Assert.DoesNotContain(word, page.Body!.TextContent, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var leavesOut in new[] { false, true })
        {
            Assert.Equal((await AskedAsync(Answers[0], leavesOut)).Body!.InnerHtml, (await AskedAsync(Answers[1], leavesOut)).Body!.InnerHtml);
            Assert.Equal((await AskedAsync(Answers[2], leavesOut)).Body!.InnerHtml, (await AskedAsync(Answers[3], leavesOut)).Body!.InnerHtml);
        }
    }

    // An empty category has no ratio, and a refusal of it that went away would tell that the category lost its last item.
    [Fact]
    public async Task CategoryThatEmptiesReadsAsOneBelowTheLimit()
    {
        var floors = new ExportFloors(1, 2, 3);
        var one = Standing with { Opinion = OpinionStanding.Outdated, Items = [.. Standing.Items.Select((item, at) => at == 0 ? item : item with { Categories = [B], Labels = [B] })] };

        var (before, after) = (await PageAsync(View(one, floors: floors)), await PageAsync(View(With(0, Emptied, one), floors: floors)));

        Assert.All(["Categoria abaixo do mínimo", "Categorias desproporcionais"], words => Assert.Contains(words, before.Body!.TextContent, StringComparison.Ordinal));
        Assert.Equal(WithoutTheKnown(before), WithoutTheKnown(after));
    }

    private static ExportItem Emptied(ExportItem item) => item with { LeftOut = ExportItem.Emptied, IsEmptied = true };

    private static ExportStanding With(int place, Func<ExportItem, ExportItem> change, ExportStanding? standing = null)
    {
        var whole = standing ?? Standing;
        return whole with { Opinion = OpinionStanding.Outdated, Items = [.. whole.Items.Select((item, at) => at == place ? change(item) : item)] };
    }

    private static Task<IHtmlDocument> AskedAsync(Func<ExportItem, ExportItem> answer, bool leavesOut) =>
        PageAsync(View(With(2, answer), Open, leavesOut, Loose), Typed with { Recipient = "", Condition = Open, LeavesOut = leavesOut });

    private static Task<IHtmlDocument> PageAsync(ReleaseView view, ReleaseAsked? asked = null) => ScreenPattern.DocumentAsync(
        typeof(ReleaseRequestScreen), new Dictionary<string, object?> { [nameof(ReleaseRequestScreen.View)] = view, [nameof(ReleaseRequestScreen.Asked)] = asked });

    private static string WithoutTheKnown(IHtmlDocument page)
    {
        foreach (var term in page.QuerySelectorAll("dt").Where(term => Known.Contains(term.TextContent.Trim(), StringComparer.Ordinal)).ToList())
        {
            term.ParentElement!.Remove();
        }

        return page.Body!.InnerHtml;
    }
}
