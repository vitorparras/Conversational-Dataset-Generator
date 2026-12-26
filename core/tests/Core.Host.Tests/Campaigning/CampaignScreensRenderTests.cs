using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Campaigning;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests.Campaigning;

/// <summary>What the screens of the campaign say of what they are given: the total of the opening, what each refusal is about and how the groups of boxes are announced.</summary>
public sealed class CampaignScreensRenderTests
{
    [Theory]
    [InlineData(3, false)]
    [InlineData(2, true)]
    public async Task TotalIsTheOneOfTheOpeningAndWhatWasEmptiedIsToldApart(int withText, bool told)
    {
        var opened = new Campaign(1, 1, "zqx-1", new CampaignDeclaration { Form = "comment", FloorPercent = 70 })
        {
            OpenedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero),
            Items = 3,
            Progress = new CampaignProgress(withText, 1),
        };

        var page = await ScreenPattern.DocumentAsync(typeof(CampaignScreen), new Dictionary<string, object?> { [nameof(CampaignScreen.Latest)] = opened });

        Assert.StartsWith("3", FactOf(page, "Itens"), StringComparison.Ordinal);
        Assert.Contains(CampaignFacts.ItemsOf(3), Status(page), StringComparison.Ordinal);
        Assert.Equal(told, Status(page).Contains(CampaignScreen.EmptiedOf(1), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, "A conta usa o código sorteado de cada item")]
    [InlineData(false, "A conta usa o número de cada item")]
    public async Task AssignmentSaysByWhatItsItemsWereDrawn(bool byCode, string said)
    {
        var board = new AssignmentBoard(1, 1, true) { ByCode = byCode };

        var page = await ScreenPattern.DocumentAsync(typeof(AssignmentScreen), new Dictionary<string, object?> { [nameof(AssignmentScreen.Board)] = board });

        Assert.Contains(said, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActionsComeAfterWhatWasDeclared(bool closed)
    {
        var latest = new Campaign(1, 1, "zqx-1", new CampaignDeclaration { Form = "comment", FloorPercent = 70 })
        {
            OpenedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero),
            ClosedAt = closed ? new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero) : null,
            Progress = new CampaignProgress(0, 0),
        };

        var page = await ScreenPattern.DocumentAsync(typeof(CampaignScreen), new Dictionary<string, object?> { [nameof(CampaignScreen.Latest)] = latest });

        var actions = Assert.Single(page.QuerySelectorAll(".actions"));
        Assert.True(actions.ClassList.Contains("actions--foot"));
        Assert.Equal("DETAILS", actions.PreviousElementSibling?.TagName);
    }

    // Two people with 64 items, half of them in pairs, read 48 each: a quarter of what each reads is 24 in all, and a quarter of the 64 would be 16.
    [Theory]
    [InlineData(25, "25% dos itens de cada pessoa, depois de 14 dias")]
    [InlineData(0, "Nenhum item")]
    public async Task ShareThatComesBackIsOfTheItemsOfEachPersonAndHasNoTotal(int percent, string said)
    {
        var declared = new CampaignDeclaration { Form = "comment", PairPercent = 50, RepeatPercent = percent, RepeatDays = 14, FloorPercent = 70 };
        var opened = new Campaign(1, 1, "zqx-1", declared) { OpenedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), Items = 64, Progress = new CampaignProgress(64, 0) };

        var shown = await ScreenPattern.DocumentAsync(typeof(CampaignScreen), new Dictionary<string, object?> { [nameof(CampaignScreen.Latest)] = opened });
        var reviewed = await ScreenPattern.DocumentAsync(typeof(CampaignReviewScreen), new Dictionary<string, object?>
        {
            [nameof(CampaignReviewScreen.Typed)] = CampaignTyped.Of(FormCollection.Empty),
            [nameof(CampaignReviewScreen.Declared)] = declared,
            [nameof(CampaignReviewScreen.Version)] = "zqx-1",
            [nameof(CampaignReviewScreen.Items)] = 64L,
            [nameof(CampaignReviewScreen.Who)] = new List<string> { "zqx-a", "zqx-b" },
        });

        Assert.All([shown, reviewed], page => Assert.Equal(("50%: 32 itens", said), (FactOf(page, "Em dupla"), FactOf(page, "Voltam à mesma pessoa"))));
    }

    [Theory]
    [InlineData(true, CampaignFormScreen.NotReviewed, CampaignFormScreen.NotOpened)]
    [InlineData(false, CampaignFormScreen.NotOpened, CampaignFormScreen.NotReviewed)]
    public async Task EveryRefusalIsAboutWhatWasTried(bool reviewing, string said, string unsaid)
    {
        CampaignDefect[][] refusals = [[CampaignDefect.AnotherOpen], [CampaignDefect.TaxonomyMissing], [CampaignDefect.TaxonomyChanged], [CampaignDefect.Floor], [CampaignDefect.Floor, CampaignDefect.StopMissing]];

        var pages = await Task.WhenAll(refusals.Select(defects => FormAsync(defects, reviewing)));

        Assert.All(pages, page => Assert.Contains($"{said}:", page.Body!.TextContent, StringComparison.Ordinal));
        Assert.All(pages, page => Assert.DoesNotContain(unsaid, page.Body!.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task IntervalOfNoDaySaysAtItsFieldWhatToCorrect()
    {
        var page = await FormAsync([CampaignDefect.RepeatDays], reviewing: true);

        Assert.Equal("Diga os dias, de 1 a 365.", page.QuerySelector($"#{CampaignTyped.DaysField}-erro")?.TextContent);
    }

    [Fact]
    public async Task DaysAreNotAnnouncedAsRequiredAndTheFormSaysWhenTheyAre()
    {
        var page = await FormAsync([], reviewing: true);

        Assert.Equal("true", page.GetElementById(CampaignTyped.RepeatField)!.GetAttribute("aria-required"));
        Assert.False(page.GetElementById(CampaignTyped.DaysField)!.HasAttribute("aria-required"));
        Assert.Contains(page.QuerySelectorAll("p.field__hint"), hint => hint.TextContent == CampaignFormScreen.WhatIsRequired);
    }

    [Fact]
    public async Task GroupOfBoxesIsAnnouncedAsRequiredAndSaysWhatWasRefusedBeforeTheChoices()
    {
        var group = GroupOf(await FormAsync([CampaignDefect.PeopleMissing], reviewing: true, new CampaignPerson(3, "zqx-pessoa")));

        Assert.Contains(CheckGroup.Required, group.QuerySelector("legend")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(["LEGEND", "P", "LABEL"], group.Children.Select(child => child.TagName));
        Assert.Equal(group.GetAttribute("aria-describedby"), group.Children[1].Id);
        Assert.Equal("INPUT", Assert.Single(group.QuerySelectorAll("[autofocus]")).TagName);
        Assert.False(group.Children[1].HasAttribute("tabindex"));
    }

    [Fact]
    public async Task GroupWithNothingToChooseTakesTheFocusOnWhatWasRefused()
    {
        var group = GroupOf(await FormAsync([CampaignDefect.PeopleMissing], reviewing: true));

        var focused = Assert.Single(group.QuerySelectorAll("[autofocus]"));
        Assert.Equal((group.GetAttribute("aria-describedby"), "-1"), (focused.Id, focused.GetAttribute("tabindex")));
    }

    private static Task<IHtmlDocument> FormAsync(CampaignDefect[] defects, bool reviewing, params CampaignPerson[] readers) =>
        ScreenPattern.DocumentAsync(typeof(CampaignFormScreen), new Dictionary<string, object?>
        {
            [nameof(CampaignFormScreen.Typed)] = CampaignTyped.Of(FormCollection.Empty),
            [nameof(CampaignFormScreen.Readers)] = readers,
            [nameof(CampaignFormScreen.Defects)] = defects,
            [nameof(CampaignFormScreen.Reviewing)] = reviewing,
        });

    private static IElement GroupOf(IHtmlDocument page) =>
        Assert.Single(page.QuerySelectorAll("fieldset"), group => group.GetAttribute("aria-describedby") == $"{CampaignTyped.WhoField}-erro");

    private static string Status(IHtmlDocument page) => Assert.Single(page.QuerySelectorAll("p.status")).TextContent;

    private static string FactOf(IHtmlDocument page, string term) => Assert.Single(page.QuerySelectorAll("dt"), found => found.TextContent == term).NextElementSibling!.TextContent;
}
