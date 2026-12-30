using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// A removal that touches an occurrence in an electronic address takes the whole address, under one marker, so that no piece of it stays in the text without its at sign; what is out of an
/// address leaves as marked. The addresses are synthetic.
/// </summary>
public sealed class WholeAddressRemovalTests
{
    private const string Address = "zqx@exemplo.invalid2-zqx";

    /// <summary>The spans the recognizer in use gave these texts, fixed here so that the test does not depend on the model.</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid2-zqx deu erro no ensaio", 0, 12, "[dado] deu erro no ensaio")]
    [InlineData("manda zqx@exemplo.invalid2-zqx ok no ensaio", 6, 18, "manda [dado] ok no ensaio")]
    [InlineData("zqx@exemplo.invalid98765-4321kg deu erro no ensaio", 12, 29, "[dado] deu erro no ensaio")]
    [InlineData("manda zqx@exemplo.invalid2x ok no ensaio", 6, 27, "manda [dado] ok no ensaio")]
    public void AddressTheRecognizerCutLeavesWhole(string raw, int start, int end, string expected)
    {
        var clean = Sanitized(InForce(), raw, Data(start, end));

        Assert.Equal((expected, 1), (clean.Text, clean.Report[^1].Count));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    [InlineData(23, 24)]
    [InlineData(0, 24)]
    public void AnyPieceOfTheAddressTakesTheWholeOfIt(int start, int end)
    {
        var clean = Sanitized($"😀 fala em {Address} hoje", Data(10 + start, 10 + end));

        Assert.Equal("😀 fala em [dado] hoje", clean.Text);
    }

    [Theory]
    [InlineData(0, 3, 12, 24)]
    [InlineData(12, 24, 0, 3)]
    [InlineData(0, 12, 6, 24)]
    public void OccurrenceToSwapInTheSameAddressLeavesWithIt(int removedStart, int removedEnd, int swappedStart, int swappedEnd)
    {
        var clean = Sanitized(InForce(), $"{Address} fala com Wvkt", Data(removedStart, removedEnd), Pseudonymized(swappedStart, swappedEnd), Pseudonymized(34, 38));

        Assert.Equal("[dado] fala com Wvkt", clean.Text);
        var kept = Assert.Single(clean.Pseudonyms).Occurrence;
        Assert.Equal("Wvkt", Cut(clean.Text, kept.Start, kept.End));
    }

    [Fact]
    public void TwoOccurrencesApartInTheSameAddressLeaveUnderOneMarker()
    {
        var clean = Sanitized($"oi {Address} fim", Data(3, 6), Data(15, 22));

        Assert.Equal(new SanitizationEdit(3, 27, SanitizationMarker.Data), Assert.Single(clean.Report[0].Edits));
        Assert.Equal("oi [dado] fim", clean.Text);
    }

    [Fact]
    public void OccurrenceThatStartsBeforeTheAddressTakesBoth()
    {
        var clean = Sanitized($"oi Wvkt {Address} fim", Data(3, 11));

        Assert.Equal("oi [dado] fim", clean.Text);
    }

    /// <summary>The date step runs before the destinations: where it takes a piece of the occurrence, it takes the address the occurrence is in.</summary>
    [Fact]
    public void RemovalOfAnEarlierStepThatTouchesTheOccurrenceTakesTheWholeAddress()
    {
        var clean = Sanitized(InForce(), "zqx@exemplo.invalid7mar2024 fim", Pseudonymized(12, 27));

        Assert.Equal("[data] fim", clean.Text);
        Assert.Empty(clean.Pseudonyms);
    }

    [Fact]
    public void AddressWithADateGluedLeavesWithTheMarkerOfTheDate()
    {
        var clean = Sanitized(InForce(), "zqx@exemplo.invalid7mar2024 fim", Data(0, 12));

        Assert.Equal("[dado] fim", clean.Text);
    }

    [Fact]
    public void RemovalThatTouchesNoOccurrenceLeavesTheAddress()
    {
        var clean = Sanitized(InForce(), "zqx@exemplo_zqx.invalid7mar2024 fim", Pseudonymized(0, 3));

        Assert.Equal("zqx@exemplo_zqx.invalid[data] fim", clean.Text);
        Assert.Equal((0, 3), (clean.Pseudonyms.Single().Occurrence.Start, clean.Pseudonyms.Single().Occurrence.End));
    }

    [Theory]
    [InlineData("Wvkt zqx@exemplo.invalid2-zqx fim", 0, 4, "[dado] zqx@exemplo.invalid2-zqx fim")]
    [InlineData("Wvkt zqx@exemplo.invalid2-zqx fim", 0, 5, "[dado]zqx@exemplo.invalid2-zqx fim")]
    [InlineData("zqx@exemplo.invalid2-zqx Wvkt fim", 25, 29, "zqx@exemplo.invalid2-zqx [dado] fim")]
    [InlineData("zqx@exemplo.invalid2-zqx Wvkt fim", 24, 29, "zqx@exemplo.invalid2-zqx[dado] fim")]
    [InlineData("oi @zqx.zqw fim", 4, 7, "oi @[dado].zqw fim")]
    [InlineData("oi zqx@casa. fim", 3, 6, "oi [dado]@casa. fim")]
    public void OccurrenceOutOfAnAddressLeavesAsMarked(string raw, int start, int end, string expected)
    {
        Assert.Equal(expected, Sanitized(raw, Data(start, end)).Text);
    }

    [Fact]
    public void AddressOnlyASwapTouchesStaysForTheSwap()
    {
        var clean = Sanitized(InForce(), $"{Address} fim", Pseudonymized(0, 12));

        Assert.Equal(($"{Address} fim", 1), (clean.Text, clean.Pseudonyms.Count));
    }

    [Fact]
    public void RerunOfATextThatHeldAPieceOfTheAddressTakesItOut()
    {
        var rerun = new SanitizationRerun(InForce()).Rerun($"{Address} fim", [Data(0, 12)], "[dado]invalid2-zqx fim");

        Assert.Equal((false, "[dado] fim"), (rerun.Identical, rerun.Result.Sanitized?.Text));
    }

    private static Sanitizer InForce() => Sanitizer(new IdentifierStep(Boundaries), new WrittenDateStep(Boundaries), new DestinationsStep());
}
