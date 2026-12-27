using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>What stops the export before the selection is made: the opinion, what is still open or held, and the labels, in this order and one at a time.</summary>
public sealed class ExportStepsTests
{
    [Theory]
    [InlineData(OpinionStanding.None, ExportRefusalKind.WithoutOpinion)]
    [InlineData(OpinionStanding.Outdated, ExportRefusalKind.OutdatedOpinion)]
    [InlineData(OpinionStanding.NotReady, ExportRefusalKind.NotReady)]
    public void SetWithoutACurrentOpinionThatSaysReadyIsRefusedBeforeAnythingElse(OpinionStanding opinion, ExportRefusalKind expected)
    {
        var selection = Of(Standing with { Opinion = opinion, OpenReports = 1, HeldTexts = 1 }, floors: new ExportFloors(null, null, null));

        Assert.Equal(expected, OnlyRefusal(selection).Kind);
        Assert.Empty(selection.Items);
        Assert.Null(selection.Digest);
    }

    /// <summary>What finds the steps the set does not show is held by the tests of the sanitization.</summary>
    [Fact]
    public void StepWithoutACaseIsRefusedBeforeTheOpinion()
    {
        var selection = Of(Standing with { StepsWithoutACase = ["zqx_nova", "zqx_outra"], Opinion = OpinionStanding.None });

        var refusal = OnlyRefusal(selection);
        Assert.Equal(ExportRefusalKind.StepWithoutACase, refusal.Kind);
        Assert.Equal(["zqx_nova", "zqx_outra"], refusal.Names);
        Assert.Null(selection.Digest);
    }

    [Fact]
    public void NotReadyNamesThePendingItems()
    {
        var refusal = OnlyRefusal(Of(Standing with { Opinion = OpinionStanding.NotReady, Pending = ["ZQX4", "ZQX2"] }));

        Assert.Equal(["ZQX2", "ZQX4"], refusal.Details);
        Assert.Equal(2, refusal.Measured);
    }

    [Fact]
    public void OpenReportsAndHeldTextsAreCountedTogetherBeforeTheLabels()
    {
        var selection = Of(With(0, item => item with { Labels = ["zqx-outra"] }) with { OpenReports = 2, HeldTexts = 3 });

        Assert.Equal([(ExportRefusalKind.OpenReport, 2m), (ExportRefusalKind.HeldText, 3m)], selection.Refusals.Select(refusal => (refusal.Kind, refusal.Measured!.Value)));
    }

    [Theory]
    [InlineData("zqx-outra")]
    [InlineData("zqx-eixo/outro")]
    public void LabelOutOfTheVersionIsRefusedNamingItAndItsItemsEvenInAnItemLeftOut(string label)
    {
        var standing = With(1, item => item with { Labels = [.. item.Labels, label], LeftOut = "zqx-motivo" });
        standing = standing with { Items = [.. standing.Items.Select(item => item.Code == "ZQX1" ? item with { Labels = [label] } : item)] };

        var refusal = OnlyRefusal(Of(standing));

        Assert.Equal((ExportRefusalKind.ForeignLabel, 2m), (refusal.Kind, refusal.Measured));
        Assert.Equal([label], refusal.Names);
        Assert.Equal(["ZQX1", "ZQX2"], refusal.Details);
    }

    [Theory]
    [InlineData("bb", "")]
    [InlineData("b2", CategoryB)]
    [InlineData(null, CategoryB)]
    public void MixedVersionsAreRefusedNamingThemAndWhatChanged(string? digest, string changed)
    {
        var refusal = OnlyRefusal(Of(Standing with { Versions = [VersionOf(Current), VersionOf("ensaio-0", digest)] }));

        Assert.Equal(ExportRefusalKind.MixedVersions, refusal.Kind);
        Assert.Equal(["ensaio-0", Current], refusal.Names);
        Assert.Equal(changed.Split(',', StringSplitOptions.RemoveEmptyEntries), refusal.Details);
    }

    [Fact]
    public void CategoryOnlyOneOfTheVersionsHasIsNamed()
    {
        var older = new ExportVersion("ensaio-0", [new(CategoryA, "aa")], []) { HasText = true };

        Assert.Equal([CategoryB], OnlyRefusal(Of(Standing with { Versions = [older, VersionOf(Current)] })).Details);
    }

    [Fact]
    public void CategoryNoVersionHasTheDigestOfIsNamed() =>
        Assert.Equal([CategoryB], OnlyRefusal(Of(Standing with { Versions = [VersionOf(Current, null), VersionOf("ensaio-0", null)] })).Details);

    [Fact]
    public void VersionOfTheCampaignWithoutItsTextIsRefusedByItsName()
    {
        var refusal = OnlyRefusal(Of(Standing with { Versions = [VersionOf(Current) with { HasText = false }] }));

        Assert.Equal(ExportRefusalKind.VersionWithoutText, refusal.Kind);
        Assert.Equal([Current], refusal.Names);
    }

    [Fact]
    public void OnlyTheVersionOfTheCampaignIsAskedForItsText() =>
        Assert.Equal(ExportRefusalKind.MixedVersions, OnlyRefusal(Of(Standing with { Versions = [VersionOf(Current), VersionOf("ensaio-0") with { HasText = false }] })).Kind);

    [Theory]
    [InlineData(ShiftStanding.NotDrawn, ExportRefusalKind.ShiftNotDrawn)]
    [InlineData(ShiftStanding.Lost, ExportRefusalKind.ShiftLost)]
    [InlineData(ShiftStanding.Unread, ExportRefusalKind.ShiftUnread)]
    [InlineData((ShiftStanding)99, ExportRefusalKind.ShiftNotDrawn)]
    public void CampaignOfADomainWithoutAShiftThatOpensIsRefusedByWhatIsWrongWithIt(ShiftStanding shift, ExportRefusalKind refusal) =>
        Assert.Equal(refusal, OnlyRefusal(Of(Standing with { Shift = shift })).Kind);

    [Fact]
    public void ShiftIsLookedAtOnlyAfterTheConditionAndTheLimits() =>
        Assert.Equal(ExportRefusalKind.TooFewItems, OnlyRefusal(Of(Standing with { Shift = ShiftStanding.NotDrawn }, floors: new ExportFloors(5, 2, 1))).Kind);

    [Fact]
    public void ItemsLeftOutForTheSameReasonAreCountedTogether()
    {
        string[] reasons = ["zqx-motivo", "zqx-outro", "zqx-motivo"];
        var staying = reasons.Select((reason, at) => Item($"ZQX{at + 5}", CategoryA) with { LeftOut = reason });

        Assert.Equal([new("zqx-motivo", 2), new("zqx-outro", 1)], Of(Standing with { Items = [.. Standing.Items, .. staying] }).LeftOut);
    }

    [Fact]
    public void ItemLeftOutIsCountedByReasonAndEntersNoCount()
    {
        var selection = Of(With(0, item => item with { LeftOut = "zqx-motivo" }) with { StaleSpans = 5 }, floors: new ExportFloors(3, 1, 2));

        Assert.Empty(selection.Refusals);
        Assert.Equal(["ZQX1", "ZQX2", "ZQX3"], selection.Items);
        Assert.Equal([new("zqx-motivo", 1)], selection.LeftOut);
        Assert.Equal([new(CategoryA, 2), new(CategoryB, 1)], selection.Categories);
        Assert.Equal(5, selection.StaleSpans);
    }
}
