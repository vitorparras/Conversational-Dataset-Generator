using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The events of a divergence: opened by the system and resolved by a person, about the divergence, with nothing of what differed nor of what was chosen.</summary>
public sealed class CustodyDivergenceEventTests
{
    private static readonly CustodyItem Divergence = new(CustodyItemKind.Divergence, 5);

    [Fact]
    public void OpeningAndResolutionNameTheDivergenceAndNothingElse()
    {
        var opened = CustodyEvent.DivergenceOpened(5);
        var resolved = CustodyEvent.DivergenceResolved(3, 5);

        Assert.Equal(
            (CustodyAuthor.System, Divergence, CustodyStep.DivergenceOpened, CustodyReason.AdministrativeAct, null),
            (opened.Author, opened.Item, opened.Step, opened.Reason, opened.Reference));
        Assert.Equal(
            (CustodyAuthor.Person(3), Divergence, CustodyStep.DivergenceResolved, CustodyReason.AdministrativeAct, null),
            (resolved.Author, resolved.Item, resolved.Step, resolved.Reason, resolved.Reference));
    }
}
