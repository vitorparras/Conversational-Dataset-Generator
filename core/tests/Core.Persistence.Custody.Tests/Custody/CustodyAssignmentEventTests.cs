using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of the assignment of items: one for the act and the person, by who did it, naming the person by the number and never by the name.</summary>
public sealed class CustodyAssignmentEventTests
{
    private static readonly CustodyItem Batch = new(CustodyItemKind.IngestionBatch, 4);

    [Fact]
    public void AssignmentAndItsRemovalNameTheActAndThePerson()
    {
        var made = CustodyEvent.AssignmentMade(CustodyAuthor.System, Batch, 7);
        var removed = CustodyEvent.AssignmentRemoved(CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.ItemText, 9), 7);

        Assert.Equal(
            (CustodyAuthor.System, Batch, CustodyStep.AssignmentMade, CustodyReason.AdministrativeAct, "pessoa/7"), (made.Author, made.Item, made.Step, made.Reason, made.Reference));
        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.ItemText, 9), CustodyStep.AssignmentRemoved, CustodyReason.AdministrativeAct, "pessoa/7"),
            (removed.Author, removed.Item, removed.Step, removed.Reason, removed.Reference));
    }

    [Fact]
    public void RefusalSaysThePersonHoldsNoGrant()
    {
        var refused = CustodyEvent.AssignmentRefused(CustodyAuthor.Person(3), 9, 7);

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.ItemText, 9), CustodyStep.AssignmentRefused, CustodyReason.AssigneeWithoutGrant, "pessoa/7"),
            (refused.Author, refused.Item, refused.Step, refused.Reason, refused.Reference));
    }
}
