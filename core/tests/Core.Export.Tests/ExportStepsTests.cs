using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>What stops the export besides the limits and the condition: the opinion, what is still open or held, the labels and the shift, all said together.</summary>
public sealed class ExportStepsTests
{
    [Theory]
    [InlineData(OpinionStanding.None, ExportRefusalKind.WithoutOpinion)]
    [InlineData(OpinionStanding.Outdated, ExportRefusalKind.OutdatedOpinion)]
    [InlineData(OpinionStanding.NotReady, ExportRefusalKind.NotReady)]
    public void SetWithoutACurrentOpinionThatSaysReadyIsRefused(OpinionStanding opinion, ExportRefusalKind expected) =>
        Assert.Equal(expected, OnlyRefusal(Of(Standing with { Opinion = opinion })).Kind);

    [Fact]
    public void EveryObstacleIsSaidAtOnce()
    {
        var foreign = With(0, item => item with { Labels = ["zqx-outra"], Condition = Strict });

        var selection = Of(
            foreign with { Opinion = OpinionStanding.Outdated, OpenReports = 2, HeldTexts = 3, Shift = ShiftStanding.Lost },
            new ExportRequest(Open, LeavesOut: false),
            new ExportFloors(5, null, 1));

        Assert.Equal(
            [
                ExportRefusalKind.OutdatedOpinion, ExportRefusalKind.OpenReport, ExportRefusalKind.HeldText, ExportRefusalKind.ForeignLabel, ExportRefusalKind.FloorNotDeclared,
                ExportRefusalKind.ConditionNotCovered, ExportRefusalKind.TooFewItems, ExportRefusalKind.ShiftLost
            ],
            selection.Refusals.Select(refusal => refusal.Kind));
        Assert.Equal([2m, 3m], selection.Refusals.Where(refusal => refusal.Kind is ExportRefusalKind.OpenReport or ExportRefusalKind.HeldText).Select(refusal => refusal.Measured!.Value));
    }

    // The condition and the limits are left unmeasured, and what is known without measuring is still said.
    [Theory]
    [InlineData(OpinionStanding.None, ExportRefusalKind.WithoutOpinion, ExportRefusalKind.NotReady)]
    [InlineData(OpinionStanding.Outdated, ExportRefusalKind.OutdatedOpinion, ExportRefusalKind.NotReady)]
    [InlineData(OpinionStanding.NotReady, ExportRefusalKind.NotReady)]
    [InlineData(OpinionStanding.Ready, ExportRefusalKind.NotReady)]
    public void SetWithAnItemThatWaitsIsRefusedAndNotMeasured(OpinionStanding opinion, params ExportRefusalKind[] expected)
    {
        var waiting = With(0, item => item with { Condition = Strict }) with { Opinion = opinion, Pending = ["ZQX4"], OpenReports = 1, Shift = ShiftStanding.NotDrawn };

        var selection = Of(waiting, new ExportRequest(Open, LeavesOut: false), new ExportFloors(9, 9, null));

        Assert.Equal([.. expected, ExportRefusalKind.OpenReport, ExportRefusalKind.FloorNotDeclared, ExportRefusalKind.ShiftNotDrawn], selection.Refusals.Select(refusal => refusal.Kind));
        Assert.Empty(selection.Items);
        Assert.Null(selection.Digest);
    }

    /// <summary>What finds the steps the set does not show is held by the tests of the sanitization.</summary>
    [Fact]
    public void StepWithoutACaseIsRefusedBesideTheOpinion()
    {
        var selection = Of(Standing with { StepsWithoutACase = ["zqx_nova", "zqx_outra"], Opinion = OpinionStanding.None });

        Assert.Equal([ExportRefusalKind.StepWithoutACase, ExportRefusalKind.WithoutOpinion], selection.Refusals.Select(refusal => refusal.Kind));
        Assert.Equal(["zqx_nova", "zqx_outra"], selection.Refusals[0].Names);
    }

    [Fact]
    public void NotReadyNamesThePendingItems()
    {
        var refusal = OnlyRefusal(Of(Standing with { Opinion = OpinionStanding.NotReady, Pending = ["ZQX4", "ZQX2"] }));

        Assert.Equal(["ZQX2", "ZQX4"], refusal.Details);
        Assert.Equal(2, refusal.Measured);
    }

    [Theory]
    [InlineData("zqx-outra")]
    [InlineData("zqx-eixo/outro")]
    public void LabelOutOfTheVersionIsRefusedNamingItAndItsItemsEvenInAnItemLeftOut(string label)
    {
        var standing = With(1, item => item with { Labels = [.. item.Labels, label], LeftOut = "zqx-motivo" });
        standing = standing with { Items = [.. standing.Items.Select(item => item.Code == "ZQX1" ? item with { Labels = [label] } : item)] };

        var refusal = OnlyRefusal(Of(standing, floors: new ExportFloors(3, 1, 2)));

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
