using System.Text;
using Core.Export;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Tests.Releasing;

/// <summary>Each thing that refuses a set stops the production at a check of its own, the first of them alone, and what is told of a production is only of that production.</summary>
public sealed class ReleaseProductionChecksTests
{
    private static readonly Dictionary<string, IReadOnlyCollection<string>> NoNames = [];

    [Theory]
    [InlineData(ExportRefusalKind.WithoutOpinion, ExportRunCheck.Opinion)]
    [InlineData(ExportRefusalKind.OutdatedOpinion, ExportRunCheck.Opinion)]
    [InlineData(ExportRefusalKind.NotReady, ExportRunCheck.Opinion)]
    [InlineData(ExportRefusalKind.OpenReport, ExportRunCheck.Reports)]
    [InlineData(ExportRefusalKind.HeldText, ExportRunCheck.Reports)]
    [InlineData(ExportRefusalKind.ForeignLabel, ExportRunCheck.Labels)]
    [InlineData(ExportRefusalKind.MixedVersions, ExportRunCheck.Labels)]
    [InlineData(ExportRefusalKind.VersionWithoutText, ExportRunCheck.Labels)]
    [InlineData(ExportRefusalKind.ConditionNotCovered, ExportRunCheck.Condition)]
    [InlineData(ExportRefusalKind.FloorNotDeclared, ExportRunCheck.Floors)]
    [InlineData(ExportRefusalKind.TooFewItems, ExportRunCheck.Floors)]
    [InlineData(ExportRefusalKind.TooFewInCategory, ExportRunCheck.Floors)]
    [InlineData(ExportRefusalKind.TooUneven, ExportRunCheck.Floors)]
    [InlineData(ExportRefusalKind.ShiftNotDrawn, ExportRunCheck.Shift)]
    [InlineData(ExportRefusalKind.ShiftLost, ExportRunCheck.Shift)]
    [InlineData(ExportRefusalKind.ShiftUnread, ExportRunCheck.Shift)]
    [InlineData(ExportRefusalKind.StepWithoutACase, ExportRunCheck.Cases)]
    public void RefusalStopsAtItsCheck(ExportRefusalKind refusal, ExportRunCheck check) => Assert.Equal(check, ReleaseProductionChecks.Of(refusal));

    [Fact]
    public void EveryRefusalHasACheck() => Assert.All(Enum.GetValues<ExportRefusalKind>(), refusal => Assert.True(Enum.IsDefined(ReleaseProductionChecks.Of(refusal))));

    [Fact]
    public void FirstCheckThatRefusesIsTheOneThatStops()
    {
        ExportRefusal[] refusals = [new(ExportRefusalKind.StepWithoutACase), new(ExportRefusalKind.TooFewItems), new(ExportRefusalKind.HeldText), new(ExportRefusalKind.ShiftLost)];

        Assert.Equal(ExportRefusalKind.HeldText, ReleaseProductionChecks.First(refusals));
        Assert.Null(ReleaseProductionChecks.First([]));
    }

    [Theory]
    [InlineData(ExportRunCheck.Opinion, ExportRunCheck.Labels, false, nameof(ReleaseCheckStanding.Passed))]
    [InlineData(ExportRunCheck.Labels, ExportRunCheck.Labels, false, nameof(ReleaseCheckStanding.Current))]
    [InlineData(ExportRunCheck.Condition, ExportRunCheck.Labels, false, nameof(ReleaseCheckStanding.NotMade))]
    [InlineData(ExportRunCheck.Labels, ExportRunCheck.Labels, true, nameof(ReleaseCheckStanding.Failed))]
    [InlineData(ExportRunCheck.Condition, ExportRunCheck.Labels, true, nameof(ReleaseCheckStanding.NotMade))]
    [InlineData(ExportRunCheck.Shift, ExportRunCheck.Labels, true, nameof(ReleaseCheckStanding.Failed))]
    [InlineData(ExportRunCheck.Shift, ExportRunCheck.Labels, false, nameof(ReleaseCheckStanding.NotMade))]
    [InlineData(ExportRunCheck.Shift, ExportRunCheck.Request, true, nameof(ReleaseCheckStanding.NotMade))]
    [InlineData(ExportRunCheck.Shift, ExportRunCheck.Cases, true, nameof(ReleaseCheckStanding.Failed))]
    [InlineData(ExportRunCheck.Floors, ExportRunCheck.Cases, true, nameof(ReleaseCheckStanding.Passed))]
    [InlineData(ExportRunCheck.Residue, ExportRunCheck.Cases, true, nameof(ReleaseCheckStanding.NotMade))]
    [InlineData(ExportRunCheck.Residue, ExportRunCheck.Cases, false, nameof(ReleaseCheckStanding.Passed))]
    public void CheckIsToldByWhereTheProductionIsAndByWhatRefusedTheSet(ExportRunCheck check, ExportRunCheck at, bool isEnded, string standing) =>
        Assert.Equal(standing, ReleaseProductionChecks.StandingOf(check, at, isEnded, [new(ExportRefusalKind.ShiftLost)]).ToString());

    [Fact]
    public void RecordWhoseNamesAreNotKnownProducesNothing()
    {
        var files = DatasetWriter.Of(ReleaseContentTests.InParts("TEXTO_1"));
        var known = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX1"] = [], ["ZQX2"] = [] };

        var (whole, partial) = (ReleaseAudit.Of(files, known, []), ReleaseAudit.Of(files, known.Where(one => one.Key == "ZQX1").ToDictionary(), []));

        Assert.Equal((false, 0), (whole.Blocks, whole.Unchecked.Count));
        Assert.True(partial.Blocks);
        Assert.Empty(partial.Findings);
        Assert.NotEmpty(partial.Unchecked);
    }

    [Fact]
    public void TextRepeatedOutsideTheItemsIsToBeReleasedOnceAndInsideThemPlaceByPlace()
    {
        const string Document = "000.000.000-01";
        DatasetFile[] files = [FileOf("itens.jsonl", Document, Document), FileOf("fora.jsonl", Document, "000.000.000-02"), FileOf("campanha.json", Document)];

        var stopping = ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, NoNames, []));
        var after = ReleaseAudit.Of(files, NoNames, stopping);

        Assert.Equal([("itens.jsonl", 1), ("itens.jsonl", 2), ("fora.jsonl", 1), ("fora.jsonl", 2)], stopping.Select(found => (found.File, found.Record)));
        Assert.All(stopping, found => Assert.Equal((0, 14, ResidueKind.Document), (found.Start, found.End, found.Kind)));
        Assert.DoesNotContain(after.Findings, finding => finding.Blocks);
    }

    [Fact]
    public void FilesWithNoTextButTheOneOfTheItemShowTheSameStretch()
    {
        var content = ReleaseContentTests.InParts("zqx 000.000.000-01");
        var whole = DatasetWriter.Of(content);
        var found = Assert.Single(ReleaseAudit.StoppingOf(whole, ReleaseAudit.Of(whole, NoNames, [])));

        var closed = DatasetWriter.Of(content with { Items = [.. content.Items.Select(item => item.Code == found.Code ? item : item with { Text = string.Empty })] });

        Assert.Equal(("itens.jsonl", "000.000.000-01"), (found.File, ReleaseAudit.StretchOf(closed, NoNames, found)));
        Assert.Equal(ReleaseAudit.StretchOf(whole, NoNames, found), ReleaseAudit.StretchOf(closed, NoNames, found));
        Assert.Equal(OutsideOf(whole), OutsideOf(closed));
    }

    [Fact]
    public void PlaceTheFilesDoNotHaveOrThatIsOfAnotherItemShowsNothing()
    {
        DatasetFile[] files = [FileOf("itens.jsonl", "000.000.000-01")];
        var found = Assert.Single(ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, NoNames, [])));

        FoundStretch[] elsewhere =
        [
            found with { File = "fora.jsonl" }, found with { Record = 2 }, found with { Part = found.Part + 50 }, found with { Start = 900, End = 914 }, found with { End = 13 }, found with { Kind = ResidueKind.Contact }, found with { Code = "ZQX404" }
        ];

        Assert.Equal("000.000.000-01", ReleaseAudit.StretchOf(files, NoNames, found));
        Assert.All(elsewhere, place => Assert.Null(ReleaseAudit.StretchOf(files, NoNames, place)));
    }

    [Fact]
    public void PlaceWhereSomethingElseIsWrittenNowShowsNothing()
    {
        var found = Assert.Single(ReleaseAudit.StoppingOf([FileOf("ficha.md", "000.000.000-01")], ReleaseAudit.Of([FileOf("ficha.md", "000.000.000-01")], NoNames, [])));

        Assert.Null(ReleaseAudit.StretchOf([FileOf("ficha.md", "zqx zqx zqx zqx")], NoNames, found));
    }

    [Fact]
    public void NameOfTheMapIsShownOnlyWithTheNamesItWasFoundBy()
    {
        DatasetFile[] files = [new("itens.jsonl", """{"codigo":"ZQX1","texto":"zqx nomeado"}"""u8.ToArray())];
        var names = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX1"] = ["nomeado"] };
        var found = Assert.Single(ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, names, [])));

        Assert.Equal((ResidueKind.MapName, "nomeado"), (found.Kind, ReleaseAudit.StretchOf(files, names, found)));
        Assert.Null(ReleaseAudit.StretchOf(files, NoNames, found));
    }

    /// <summary>Who opens and who releases read the same place again: what is shown is the part alone, and its release lets the set out.</summary>
    [Theory]
    [InlineData("itens.jsonl", "oi Zqx [contato]", "Zqx")]
    [InlineData("fora.jsonl", "oi zqx [contato]", "zqx")]
    [InlineData("itens.jsonl", "[contato]-Zqw oi", "Zqw")]
    public void PartOfANameBesideAContactIsShownAndReleased(string name, string text, string part)
    {
        DatasetFile[] files = [new(name, Encoding.UTF8.GetBytes($$"""{"codigo":"ZQX1","texto":"{{text}}"}"""))];
        var names = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX1"] = ["Zqx Zqw"] };

        var found = Assert.Single(ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, names, [])));
        var after = ReleaseAudit.Of(files, names, [found]);

        Assert.Equal((ResidueKind.MapName, part), (found.Kind, ReleaseAudit.StretchOf(files, names, found)));
        Assert.Null(ReleaseAudit.StretchOf(files, NoNames, found));
        Assert.False(after.Blocks);
        Assert.False(Assert.Single(after.Findings).Blocks);
    }

    [Fact]
    public void PlaceKeptWithoutAnItemIsShownInARecordThatHasACode()
    {
        DatasetFile[] files = [new("fora.jsonl", """{"codigo":"ZQX1","texto":"000.000.000-01"}"""u8.ToArray())];
        var found = Assert.Single(ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, NoNames, [])));

        Assert.Equal("ZQX1", found.Code);
        Assert.Equal("000.000.000-01", ReleaseAudit.StretchOf(files, NoNames, found with { Code = null }));
    }

    [Fact]
    public void ProductionKeepsAtMostSoManyFindingsAndTheNextOneBringsTheOthers()
    {
        DatasetFile[] files = [FileOf("itens.jsonl", [.. Enumerable.Repeat("000.000.000-01", 201)])];

        var first = ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, NoNames, []));
        var next = ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, NoNames, first));

        Assert.Equal(200, first.Count);
        Assert.Equal(201, Assert.Single(next).Record);
    }

    [Theory]
    [InlineData("itens.jsonl")]
    [InlineData("fora.jsonl")]
    public void StretchThatIsAlsoANameOfTheMapIsReleasedOneKindAtATime(string name)
    {
        const string Contact = "zqx@exemplo.invalid";
        DatasetFile[] files = [new(name, Encoding.UTF8.GetBytes($$"""{"codigo":"ZQX1","texto":"{{Contact}}"}"""))];
        var names = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX1"] = [Contact] };

        var stopping = ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, names, []));
        var left = ReleaseAudit.StoppingOf(files, ReleaseAudit.Of(files, names, [.. stopping.Where(found => found.Kind == ResidueKind.Contact)]));

        Assert.Equal([ResidueKind.Contact, ResidueKind.MapName], stopping.Select(found => found.Kind).Order());
        Assert.Equal(ResidueKind.MapName, Assert.Single(left).Kind);
    }

    [Fact]
    public void WhatIsToldOfAProductionIsNotToldOfTheNextOne()
    {
        var progress = new ReleaseProgress();
        progress.Tell(new OpenExportRun(7, 3), new ReleaseProgressNote(ExportRunCheck.Seal));

        Assert.Equal(new ReleaseProgressNote(ExportRunCheck.Seal) { Run = 7 }, progress.Of(3, 7));
        Assert.Equal((null, null), (progress.Of(3, 8), progress.Of(4, 7)));
    }

    // Each text is a record of the file, in its first part.
    private static IEnumerable<(string Name, string Bytes)> OutsideOf(IEnumerable<DatasetFile> files) =>
        files.Where(file => file.Name != "itens.jsonl").Select(file => (file.Name, Convert.ToHexString(file.Content.Span)));

    private static DatasetFile FileOf(string name, params string[] texts) => new(name, Encoding.UTF8.GetBytes(string.Join('\n', texts.Select(text => $"\"{text}\""))));
}
