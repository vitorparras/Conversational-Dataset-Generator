using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first third of the texts: each protected text column written in clear fails the detector, named with the ones written before it.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueTextTamperingTests
{
    [DatabaseFact]
    public Task Ca4TextColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.TextColumns, material => material.Texts.Keys, ..OpaqueTampering.TextThird);

    // A text column added to the storage grows a third: past what one test tampers with in its time, the three classes are not enough.
    [Fact]
    public void EachThirdOfTheTextsStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.TextThird <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.TextColumns.Count} text columns make thirds of {OpaqueTampering.TextThird}: past {OpaqueTampering.MostColumnsPerTest}, split the texts in a fourth class of its own.");
}
