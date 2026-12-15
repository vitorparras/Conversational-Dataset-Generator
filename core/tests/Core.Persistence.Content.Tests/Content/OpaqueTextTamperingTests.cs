using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first quarter of the texts: each protected text column written in clear fails the detector, named with the ones written before it.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueTextTamperingTests
{
    [DatabaseFact]
    public Task Ca4TextColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.TextColumns, material => material.Texts.Keys, ..OpaqueTampering.TextQuarter);

    // A text column added to the storage grows a quarter: past what one test tampers with in its time, the four classes are not enough.
    [Fact]
    public void EachQuarterOfTheTextsStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.TextQuarter <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.TextColumns.Count} text columns make quarters of {OpaqueTampering.TextQuarter}: past {OpaqueTampering.MostColumnsPerTest}, split the texts in a fifth class of its own.");
}
