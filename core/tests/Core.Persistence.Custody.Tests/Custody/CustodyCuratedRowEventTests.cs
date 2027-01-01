using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of an entry of the glossary, of a doubt about a term and of a decision of criterion: of the person who wrote it, about the row by its number, with no reference, so that no text is told.</summary>
public sealed class CustodyCuratedRowEventTests
{
    [Fact]
    public void EntryIsOfWhoWroteItAboutItsNumberWithNoReference() =>
        AssertTold(CustodyEvent.GlossaryEntryWritten(3, 12), CustodyItemKind.GlossaryEntry, CustodyStep.GlossaryEntryWritten);

    [Fact]
    public void DoubtIsOfWhoRaisedItAboutItsNumberWithNoReference() =>
        AssertTold(CustodyEvent.GlossaryDoubtRaised(3, 12), CustodyItemKind.GlossaryDoubt, CustodyStep.GlossaryDoubtRaised);

    [Fact]
    public void DecisionIsOfWhoDecidedAboutItsNumberWithNoReference() =>
        AssertTold(CustodyEvent.CriterionDecided(3, 12), CustodyItemKind.CriterionDecision, CustodyStep.CriterionDecided);

    private static void AssertTold(CustodyEvent told, CustodyItemKind kind, CustodyStep step) => Assert.Equal(
        (CustodyAuthor.Person(3), new CustodyItem(kind, 12), step, CustodyReason.AdministrativeAct, null, null),
        (told.Author, told.Item, told.Step, told.Reason, told.Reference, told.Corrects));
}
