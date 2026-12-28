using Core.Persistence.Content.Exporting;

namespace Core.Persistence.Tests.Content;

/// <summary>The totals of an export add every reason in one number and tell apart only the items that have no text anymore.</summary>
public sealed class ExportTotalsTests
{
    [Theory]
    [InlineData("emptied", 2)]
    [InlineData("zqx-outro", 0)]
    public void OnlyTheEmptiedAreToldApartFromWhatStaysOut(string reason, int emptied)
    {
        var counts = SeededExportRequests.Draft(1).Counts with { LeftOut = new Dictionary<string, int>(StringComparer.Ordinal) { [reason] = 2, ["zqx-restrito"] = 3 } };

        Assert.Equal(new ExportTotals(12, 5, emptied), ExportTotals.Of(counts));
    }

    [Fact]
    public void NothingCountedHasNoTotals() =>
        Assert.Equal("counts", Assert.Throws<ArgumentNullException>(() => ExportTotals.Of(null!)).ParamName);

    [Fact]
    public void ItemWhoseTextWasNotReadHasNone() => Assert.Empty(new GatheredItem("zqx-1", "comment") { SanitizationVersion = "zqx-1" }.Text);
}
