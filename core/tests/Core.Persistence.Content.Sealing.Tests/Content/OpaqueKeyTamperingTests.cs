using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Criterion 4 of requirement 003 for the first third of the keys: each wrapped key written in clear fails the detector, named with the ones before it, and is found in the files.</summary>
[Trait("Category", "Database")]
public sealed class OpaqueKeyTamperingTests
{
    [DatabaseFact]
    public Task Ca4KeyColumnsThatWriteInClearFailTheDetectorAndAreNamedTogether() =>
        OpaqueTampering.TamperOneAfterAnotherAsync(OpaqueStorage.KeyColumnsWrapped, material => material.Keys.Keys, ..OpaqueTampering.KeyThird);

    // A key column added to the storage grows a third: past what one test tampers with in its time, the three classes are not enough.
    [Fact]
    public void EachThirdOfTheKeysStaysWithinWhatOneTestTampersWith() =>
        Assert.True(
            OpaqueTampering.KeyThird <= OpaqueTampering.MostColumnsPerTest,
            $"{OpaqueStorage.KeyColumnsWrapped.Count} key columns make thirds of {OpaqueTampering.KeyThird}: past {OpaqueTampering.MostColumnsPerTest}, split the keys in a fourth class of its own.");
}
