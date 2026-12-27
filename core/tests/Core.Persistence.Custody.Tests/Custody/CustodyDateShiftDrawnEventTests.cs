using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The event of the shift of the dates drawn for a domain: the system's, about the domain, for an administrative act, with no reference, so that nothing of the shift is told.</summary>
public sealed class CustodyDateShiftDrawnEventTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    public void DrawIsTheSystemsAboutThatDomainWithNoReference(int domainId)
    {
        var drawn = CustodyEvent.DateShiftDrawn(domainId);

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DateShiftDrawn, CustodyReason.AdministrativeAct, null, null),
            (drawn.Author, drawn.Item, drawn.Step, drawn.Reason, drawn.Reference, drawn.Corrects));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DrawWithoutAPositiveDomainNumberIsRefusedByTheDomainParameter(int domainId)
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.DateShiftDrawn(domainId));

        Assert.Equal("domainId", refused.ParamName);
    }

    [Fact]
    public void DrawAsAPlainEventIsRefused() =>
        _ = Assert.Throws<ArgumentException>(
            () => CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, 9), CustodyStep.DateShiftDrawn, CustodyReason.AdministrativeAct));

    [Fact]
    public void StepIsWrittenUnderItsName() => Assert.Equal("date_shift_drawn", CustodyNames.Of(CustodyStep.DateShiftDrawn));
}
