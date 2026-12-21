using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of a measurement: by the person who evaluates, about the measurement, naming the grant and nothing of the numbers.</summary>
public sealed class CustodyMeasurementEventTests
{
    [Fact]
    public void MeasurementNamesThePersonTheMeasurementAndTheGrantAndNothingElse()
    {
        var recorded = CustodyEvent.MeasurementRecorded(3, 5, 7);

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.Measurement, 5), CustodyStep.MeasurementRecorded, CustodyReason.AdministrativeAct, "concessao/7"),
            (recorded.Author, recorded.Item, recorded.Step, recorded.Reason, recorded.Reference));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MeasurementWithoutAGrantIsNoEvent(long grant) =>
        Assert.Equal("grantId", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.MeasurementRecorded(3, 5, grant)).ParamName);
}
