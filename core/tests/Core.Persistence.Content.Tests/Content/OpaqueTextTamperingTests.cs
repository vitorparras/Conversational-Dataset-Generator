using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first half of the texts: each protected text column written in clear fails the detector, named with the ones written before it.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueTextTamperingTests
{
    [DatabaseFact]
    public Task Ca4TextColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.TextColumns, material => material.Texts.Keys, ..OpaqueTampering.TextHalf);

    // A text column added to the storage grows a half: past what one test tampers with in its time, the two classes are not enough.
    [Fact]
    public void EachHalfOfTheTextsStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.TextHalf <= OpaqueTampering.MostTextsPerTest,
            $"{OpaqueStorage.TextColumns.Count} text columns make halves of {OpaqueTampering.TextHalf}: past {OpaqueTampering.MostTextsPerTest}, split the texts in a third class of its own.");
}
