using Core.Export;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Npgsql;

namespace Core.Host.Tests.Releasing;

/// <summary>The check says what the production would stop by, never more than it could read, and says nothing yet of what may pass.</summary>
public sealed class ReleaseCheckTests
{
    private const string Name = "Zqxana Qzvíla";

    private static readonly IReadOnlyCollection<string> None = [];

    private static readonly DatasetCut Cut = new()
    {
        CoreVersion = "9.9.9",
        SanitizationVersion = "7",
        Request = new ExportRequest("zqx_media", LeavesOut: true),
        Conditions = ["zqx_restrita", "zqx_media"],
        Floors = new ExportFloors(1, 1, 4),
        SealWords = string.Empty,
    };

    [Fact]
    public void SetWithNothingToStopItIsClear()
    {
        var check = Checked("TEXTO_1", Name);

        Assert.Equal(ExportCheckOutcome.Clear, check!.Outcome);
        Assert.Empty(check.Findings);
    }

    [Theory]
    [InlineData("TEXTO 000.000.000-01", ResidueKind.Document)]
    [InlineData("TEXTO zqxabc@exemplo.invalid e zqxdef@exemplo.invalid", ResidueKind.Contact)]
    [InlineData("TEXTO zqxana qzvila", ResidueKind.MapName)]
    public void WhatStopsTheProductionIsToldOnceByItsItemAndKind(string text, ResidueKind kind)
    {
        var check = Checked(text, Name);

        Assert.Equal(ExportCheckOutcome.Blocked, check!.Outcome);
        Assert.Equal([new ExportFinding("ZQX1", kind)], check.Findings);
    }

    /// <summary>What only the manifest says stops the set as what the files say does, and is of no item.</summary>
    [Fact]
    public void WhatOnlyTheManifestSaysStopsTheSet()
    {
        var asked = Cut with { Conditions = ["zqx_media", "zqx@exemplo.invalid"] };

        var check = ReleaseCheck.Of(new ReleaseGathering { Content = ReleaseContentTests.InParts("TEXTO_1"), Cut = asked, Names = Names(None) });

        Assert.Equal(ExportCheckOutcome.Blocked, check!.Outcome);
        Assert.Equal([new ExportFinding(null, ResidueKind.Contact)], check.Findings);
    }

    [Theory]
    [InlineData("pt_core_news_md@3.8.0", "pt_core_news_md@3.7.0", ExportCheckOutcome.Clear)]
    [InlineData("pt_core_news_md@3.8.0", "zqx@exemplo.invalid", ExportCheckOutcome.Blocked)]
    public void ModelsTheItemsWereReadByStopNothingAndAnAddressInTheirPlaceDoes(string first, string second, ExportCheckOutcome expected)
    {
        var check = ReleaseCheck.Of(new ReleaseGathering { Content = ReadBy(first, second), Cut = Cut, Names = Names(None) });

        Assert.Equal(expected, check!.Outcome);
    }

    [Theory]
    [InlineData("TEXTO_1")]
    [InlineData("TEXTO 000.000.000-01")]
    public void ItemWhoseMapDoesNotOpenLeavesTheSetUnread(string text)
    {
        var names = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX2"] = None };

        var check = ReleaseCheck.Of(new ReleaseGathering { Content = ReleaseContentTests.InParts(text), Cut = Cut, Names = names });

        Assert.Equal(ExportCheckOutcome.Unread, check!.Outcome);
        Assert.Empty(check.Findings);
    }

    [Fact]
    public void SetThatIsNoLongerTheOneAskedForHasChanged()
    {
        ReleaseGathering[] changed =
        [
            new() { Refusals = [new ExportRefusal(ExportRefusalKind.OutdatedOpinion)] },
            new() { Differences = [new ExportDifference("zqx", 2, 1)] }
        ];

        Assert.All(changed, gathering => Assert.Equal(ExportCheckOutcome.Changed, ReleaseCheck.Of(gathering)!.Outcome));
    }

    [Theory]
    [InlineData(ExportRefusalKind.VersionWithoutText)]
    [InlineData(ExportRefusalKind.FloorNotDeclared)]
    [InlineData(ExportRefusalKind.ShiftNotDrawn)]
    [InlineData(ExportRefusalKind.ShiftLost)]
    [InlineData(ExportRefusalKind.StepWithoutACase)]
    public void FaultOfTheServerIsNeverToldAsAChangeOfTheSet(ExportRefusalKind fault)
    {
        var alone = new ReleaseGathering { Refusals = [new ExportRefusal(fault)] };
        var withAChange = new ReleaseGathering { Refusals = [new ExportRefusal(fault), new ExportRefusal(ExportRefusalKind.OutdatedOpinion)] };

        Assert.Equal(ExportCheckOutcome.Unread, ReleaseCheck.Of(alone)!.Outcome);
        Assert.Equal(ExportCheckOutcome.Changed, ReleaseCheck.Of(withAChange)!.Outcome);
    }

    [Fact]
    public void WhatMayPassIsNoResult()
    {
        Assert.Null(ReleaseCheck.Of(new ReleaseGathering { Refusals = [new ExportRefusal(ExportRefusalKind.OutdatedOpinion), new ExportRefusal(ExportRefusalKind.ShiftUnread)] }));
        Assert.Null(ReleaseCheck.Of(new ReleaseGathering { Unread = "ZQX1", Reason = ContentReadOutcome.NotRecorded }));
    }

    // The message of the database may carry a word of the material; its code never does.
    [Fact]
    public void FailureIsToldByItsTypeWithTheCodeOfTheDatabaseAndNeverItsMessage()
    {
        Assert.Equal("PostgresException 42P01", ReleaseCheckService.TypeOf(new PostgresException("zqx", "ERROR", "ERROR", "42P01")));
        Assert.Equal("NpgsqlException", ReleaseCheckService.TypeOf(new NpgsqlException("zqx")));
        Assert.Equal("InvalidOperationException", ReleaseCheckService.TypeOf(new InvalidOperationException("zqx")));
        Assert.Equal("FormatException 42P01", ReleaseCheckService.TypeOf(new FormatException("zqx", new PostgresException("zqx", "ERROR", "ERROR", "42P01"))));
    }

    [Fact]
    public void FailureOfTheDatabaseInsideAnotherMayPassAndADefectDoesNot()
    {
        Assert.True(ReleaseCheckService.MayPass(new InvalidOperationException("zqx", new NpgsqlException())));
        Assert.True(ReleaseCheckService.MayPass(new InvalidOperationException("zqx", new IOException())));
        Assert.False(ReleaseCheckService.MayPass(new InvalidOperationException("zqx")));
    }

    [Fact]
    public void TextThatIsNotReadAndCampaignThatIsNotThereLeaveTheSetUnread()
    {
        Assert.Equal(ExportCheckOutcome.Unread, ReleaseCheck.Of(new ReleaseGathering { Unread = "ZQX1", Reason = ContentReadOutcome.Emptied })!.Outcome);
        Assert.Equal(ExportCheckOutcome.Unread, ReleaseCheck.Of(new ReleaseGathering())!.Outcome);
    }

    private static Dictionary<string, IReadOnlyCollection<string>> Names(IReadOnlyCollection<string> first) => new() { ["ZQX1"] = first, ["ZQX2"] = None };

    private static DatasetContent ReadBy(string first, string second)
    {
        var content = ReleaseContentTests.InParts("TEXTO_1");
        return content with { Items = [content.Items[0] with { ModelVersion = first }, content.Items[1] with { ModelVersion = second }] };
    }

    private static ExportCheck? Checked(string text, params string[] names) => ReleaseCheck.Of(new ReleaseGathering
    {
        Content = ReleaseContentTests.InParts(text),
        Cut = Cut,
        Names = Names(names)
    });
}
