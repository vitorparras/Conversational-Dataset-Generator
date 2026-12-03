using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first half of the keys: each wrapped key written in clear fails the detector, named with the ones before it, and is found in the files.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueKeyTamperingTests
{
    [DatabaseFact]
    public Task Ca4KeyColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.KeyColumnsWrapped, material => material.Keys.Keys, ..OpaqueTampering.KeyHalf);

    // A key column added to the storage grows a half: past what one test tampers with in its time, the two classes are not enough.
    [Fact]
    public void EachHalfOfTheKeysStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.KeyHalf <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.KeyColumnsWrapped.Count} key columns make halves of {OpaqueTampering.KeyHalf}: past {OpaqueTampering.MostColumnsPerTest}, split the keys in a third class of its own.");
}
