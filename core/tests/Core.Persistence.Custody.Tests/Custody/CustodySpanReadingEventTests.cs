using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of a reading of an item by its spans: of the person who read, about the reading by its number, with no reference, so that no text goes to the chain.</summary>
public sealed class CustodySpanReadingEventTests
{
    [Fact]
    public void ReadingIsOfWhoReadAboutItsNumberWithNoReference()
    {
        var told = CustodyEvent.ReadingRecorded(3, 12);

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.SpanReading, 12), CustodyStep.ReadingRecorded, CustodyReason.AdministrativeAct, null, null),
            (told.Author, told.Item, told.Step, told.Reason, told.Reference, told.Corrects));
    }
}
