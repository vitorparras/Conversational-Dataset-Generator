using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;

namespace Core.Host.Tests.Releasing;

/// <summary>What each refusal says on the screen, and where it leads.</summary>
public sealed class ReleaseObstaclesTests
{
    public static TheoryData<ExportRefusalKind> EveryKind => [.. Enum.GetValues<ExportRefusalKind>()];

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void EveryRefusalHasItsWords(ExportRefusalKind kind)
    {
        var obstacle = ReleaseObstacles.Of(new ExportRefusal(kind) { Names = ["zqx-nome"], Measured = 2, Limit = 3 }, ReleaseCase.View(ReleaseCase.Standing));

        Assert.All([obstacle.Name, obstacle.Detail, obstacle.Where], words => Assert.False(string.IsNullOrWhiteSpace(words)));
        Assert.DoesNotContain(kind.ToString(), $"{obstacle.Name} {obstacle.Detail}", StringComparison.Ordinal);
    }

    [Fact]
    public void OutdatedOpinionSaysThatTheSetOrHowItIsCountedChanged() =>
        Assert.StartsWith("O conjunto, ou a forma de contá-lo, mudou depois dele.", ReleaseObstacles.Of(new ExportRefusal(ExportRefusalKind.OutdatedOpinion), ReleaseCase.View(ReleaseCase.Standing)).Detail, StringComparison.Ordinal);

    [Fact]
    public void RefusalNobodyWroteWordsForIsNotShownAsAnother() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReleaseObstacles.Of(new ExportRefusal((ExportRefusalKind)99), ReleaseCase.View(ReleaseCase.Standing)));

    // The condition is of the request, and a campaign that is no longer the last gets no opinion: neither is mended with the request kept.
    [Theory]
    [InlineData(ExportRefusalKind.OpenReport, true, true)]
    [InlineData(ExportRefusalKind.OpenReport, false, true)]
    [InlineData(ExportRefusalKind.HeldText, false, true)]
    [InlineData(ExportRefusalKind.OutdatedOpinion, true, true)]
    [InlineData(ExportRefusalKind.OutdatedOpinion, false, false)]
    [InlineData(ExportRefusalKind.WithoutOpinion, false, false)]
    [InlineData(ExportRefusalKind.NotReady, false, false)]
    [InlineData(ExportRefusalKind.ConditionNotCovered, true, false)]
    [InlineData(ExportRefusalKind.ForeignLabel, true, false)]
    [InlineData(ExportRefusalKind.MixedVersions, true, false)]
    public void RequestIsMendedOnlyByWhatDoesNotAskForAnother(ExportRefusalKind kind, bool isLast, bool isMended)
    {
        var last = ReleaseCase.View(ReleaseCase.Standing);
        var view = last with { Campaign = last.Campaign with { IsLast = isLast }, Selection = last.Selection with { Refusals = [new ExportRefusal(kind)] } };

        Assert.Equal(isMended, ReleaseObstacles.CanBeMended(view));
    }

    [Theory]
    [InlineData(ExportRefusalKind.WithoutOpinion)]
    [InlineData(ExportRefusalKind.OutdatedOpinion)]
    [InlineData(ExportRefusalKind.NotReady)]
    public void OpinionOfACampaignThatIsNoLongerTheLastIsNotAskedFor(ExportRefusalKind kind)
    {
        var last = ReleaseCase.View(ReleaseCase.Standing);
        var superseded = last with { Campaign = last.Campaign with { IsLast = false } };

        var (asked, told) = (ReleaseObstacles.Of(new ExportRefusal(kind), last), ReleaseObstacles.Of(new ExportRefusal(kind), superseded));

        Assert.Equal(ScreenPaths.Opinion, asked.Href);
        Assert.DoesNotContain(ReleaseObstacles.Superseded, asked.Detail, StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.Campaign, told.Href);
        Assert.EndsWith(ReleaseObstacles.Superseded, told.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ExportRefusalKind.TooFewItems, "O mínimo é 1.500.")]
    [InlineData(ExportRefusalKind.TooFewInCategory, "O mínimo é 1.500 em cada categoria. A Avaliação vê na Medição quais têm poucas respostas: fale com ela.")]
    [InlineData(ExportRefusalKind.TooUneven, "A maior pode ter até 1.500 vezes a menor.")]
    public void LimitNotMetSaysOnlyTheLimitAndLeadsToTheOpinionOfTheLastCampaign(ExportRefusalKind kind, string words)
    {
        var refusal = new ExportRefusal(kind) { Names = ["zqx-nome"], Measured = 7, Limit = 1500 };
        var last = ReleaseCase.View(ReleaseCase.Standing);

        Assert.Equal((words, ScreenPaths.Opinion), Said(last));
        Assert.Equal((words, ScreenPaths.Campaign), Said(last with { Campaign = last.Campaign with { IsLast = false } }));

        (string, string?) Said(ReleaseView view)
        {
            var said = ReleaseObstacles.Of(refusal, view);
            return (said.Detail, said.Href);
        }
    }

    [Fact]
    public void ReadingsOfSeveralVersionsNameTheVersionsAndNoCategory()
    {
        var refusal = new ExportRefusal(ExportRefusalKind.MixedVersions) { Names = ["ensaio-0", "ensaio-1"], Details = [ReleaseCase.A] };

        Assert.Equal("Versões ensaio-0, ensaio-1", ReleaseObstacles.Of(refusal, ReleaseCase.View(ReleaseCase.Standing)).Detail);
    }
}
