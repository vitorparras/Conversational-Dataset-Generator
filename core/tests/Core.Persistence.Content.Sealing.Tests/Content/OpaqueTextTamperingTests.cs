using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first sixth of the texts: each protected text column written in clear fails the detector, named with the ones written before it.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueTextTamperingTests
{
    [DatabaseFact]
    public Task Ca4TextColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.TextColumns, material => material.Texts.Keys, ..OpaqueTampering.TextSixth);

    // A text column added to the storage grows a sixth: past what one test tampers with in its time, the six classes are not enough.
    [Fact]
    public void EachSixthOfTheTextsStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.TextSixth <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.TextColumns.Count} text columns make sixths of {OpaqueTampering.TextSixth}: past {OpaqueTampering.MostColumnsPerTest}, split the texts in a seventh class of its own.");
}
