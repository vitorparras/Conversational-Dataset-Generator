using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// A removal reaches over the whole of every occurrence it touches, on either side, and the edits that then overlap become one removal, from the first start to the last end, under
/// the marker of the first that has one. The names are synthetic.
/// </summary>
public sealed class WholeRemovalsTests
{
    private const string Raw = "zqxtokzqx fim";

    [Fact]
    public void RemovalAtTheEndOfAnOccurrenceReachesBackOverItsStart()
    {
        var cutting = new FixedStep("zqx_fim", _ => [new SanitizationEdit(6, 9, SanitizationMarker.Document)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Data(0, 9));

        Assert.Equal("[documento] fim", clean.Text);
    }

    [Fact]
    public void RemovalsAnOccurrenceJoinsBecomeOneUnderTheMarkerOfTheFirst()
    {
        var cutting = new FixedStep("zqx_duas", _ => [new SanitizationEdit(0, 2, SanitizationMarker.Document), new SanitizationEdit(5, 7, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Data(1, 6));

        Assert.Equal(new SanitizationEdit(0, 7, SanitizationMarker.Document), Assert.Single(clean.Report[0].Edits));
        Assert.Equal("[documento]qx fim", clean.Text);
    }

    [Fact]
    public void RewriteARemovalReachesJoinsItUnderTheMarkerOfTheRemoval()
    {
        var cutting = new FixedStep("zqx_mista", _ => [SanitizationEdit.Rewriting(0, 2, "x", Boundaries), new SanitizationEdit(5, 7, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Data(1, 6));

        Assert.Equal("[dado]qx fim", clean.Text);
    }

    [Fact]
    public void RewriteThatTouchesAnOccurrenceStaysAsTheStepWroteIt()
    {
        var cutting = new FixedStep("zqx_reescrita", _ => [SanitizationEdit.Rewriting(0, 2, "x", Boundaries), new SanitizationEdit(10, 13, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting), Raw, Preserved(1, 6));

        Assert.Equal("xxtokzqx [dado]", clean.Text);
    }

    [Fact]
    public void RemovalThatEndsWhereTheAddressStartsDoesNotWidenTheOneAtItsEnd()
    {
        var cutting = new FixedStep("zqx_pontas", _ => [new SanitizationEdit(0, 3, SanitizationMarker.Document), new SanitizationEdit(12, 15, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting), "ok zqx@casa.zqx");

        Assert.Equal("[documento]zqx@casa.[dado]", clean.Text);
    }

    /// <summary>The filler of Hangul is a letter that shows nothing, so it is no rest of the address.</summary>
    [Fact]
    public void LetterNobodySeesAfterTheRemovalDoesNotTakeTheAddress()
    {
        var cutting = new FixedStep("zqx_fim", _ => [new SanitizationEdit(9, 12, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting), "zqx@casa.zqx\u3164 fim");

        Assert.Equal("zqx@casa.[dado]\u3164 fim", clean.Text);
    }

    [Fact]
    public void OccurrenceThatCoversNothingDoesNotWidenTheRemoval()
    {
        var cutting = new FixedStep("zqx_fim", _ => [new SanitizationEdit(9, 12, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting), "zqx@casa.zqx fim", Preserved(10, 10));

        Assert.Equal("zqx@casa.[dado] fim", clean.Text);
    }

    [Fact]
    public void WordBetweenTwoRemovalsTakesTheWholeAddress()
    {
        var cutting = new FixedStep("zqx_partes", _ => [new SanitizationEdit(4, 8, SanitizationMarker.Data), new SanitizationEdit(13, 16, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting), "zqx@casa.zqx.zqw fim");

        Assert.Equal("[dado] fim", clean.Text);
    }
}
