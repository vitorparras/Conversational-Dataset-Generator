using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first seventh of the texts: each protected text column written in clear fails the detector, named with the ones written before it.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueTextTamperingTests
{
    [DatabaseFact]
    public Task Ca4TextColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.TextColumns, material => material.Texts.Keys, ..OpaqueTampering.TextSeventh);

    // A text column added to the storage grows a seventh: past what one test tampers with in its time, the seven classes are not enough.
    [Fact]
    public void EachSeventhOfTheTextsStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.TextSeventh <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.TextColumns.Count} text columns make sevenths of {OpaqueTampering.TextSeventh}: past {OpaqueTampering.MostColumnsPerTest}, split the texts in an eighth class of its own.");
}
