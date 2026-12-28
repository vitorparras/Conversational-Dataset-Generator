using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;

namespace Core.Persistence.Tests.Content;

/// <summary>The kind of a finding is kept by its word and read back as the same kind; only the kinds that stop the production have one.</summary>
public sealed class ExportFindingWordsTests
{
    [Theory]
    [InlineData(ResidueKind.Document)]
    [InlineData(ResidueKind.Contact)]
    [InlineData(ResidueKind.MapName)]
    public void KindKeptIsReadBackAsItIs(ResidueKind kind)
    {
        var found = Assert.Single(ExportChecks.FindingsOf($"7:{ExportChecks.Of(kind)}", []));

        Assert.Equal((7L, kind, false), (found.Item, found.Kind, found.IsEmptied));
    }

    [Theory]
    [InlineData(ResidueKind.SuspectedName)]
    [InlineData(ResidueKind.Date)]
    [InlineData(ResidueKind.Holiday)]
    [InlineData(ResidueKind.Year)]
    [InlineData((ResidueKind)99)]
    public void KindThatStopsNothingIsNotKept(ResidueKind kind) =>
        Assert.Equal("kind", Assert.Throws<ArgumentOutOfRangeException>(() => ExportChecks.Of(kind)).ParamName);

    [Theory]
    [InlineData("zqx")]
    [InlineData("suspected_name")]
    public void WordOfNoKindIsRefused(string word) =>
        Assert.Throws<InvalidOperationException>(() => ExportChecks.FindingsOf($"7:{word}", []));

    [Fact]
    public void WordOfNoOutcomeIsRefused() =>
        Assert.Throws<InvalidOperationException>(() => ExportChecks.OutcomeOf("zqx"));
}
