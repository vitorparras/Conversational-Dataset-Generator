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
        var cutting = new FixedStep("zqx_fim", _ => [new SanitizationEdit(6, 9, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Credential(0, 9));

        Assert.Equal("[dado] fim", clean.Text);
    }

    [Fact]
    public void RemovalsAnOccurrenceJoinsBecomeOneUnderTheMarkerOfTheFirst()
    {
        var cutting = new FixedStep("zqx_duas", _ => [new SanitizationEdit(0, 2, SanitizationMarker.Credential), new SanitizationEdit(5, 7, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Data(1, 6));

        Assert.Equal(new SanitizationEdit(0, 7, SanitizationMarker.Credential), Assert.Single(clean.Report[0].Edits));
        Assert.Equal("[credencial]qx fim", clean.Text);
    }

    [Fact]
    public void RewriteARemovalReachesJoinsItUnderTheMarkerOfTheRemoval()
    {
        var cutting = new FixedStep("zqx_mista", _ => [SanitizationEdit.Rewriting(0, 2, "x", Boundaries), new SanitizationEdit(5, 7, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), Raw, Data(1, 6));

        Assert.Equal("[dado]qx fim", clean.Text);
    }
}
