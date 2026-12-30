using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Ingestion.Tests.Pseudonymizing;
using Core.Tests.Support.Harness;
using CsCheck;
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
    public void AddressWithADateGluedLeavesWholeWithTheDate()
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

    /// <summary>The number and the date a step takes from an address it does not find take the whole of it when they touch an occurrence.</summary>
    [Theory]
    [InlineData("frase com zqx.98765-4321@exemplo..invalid no ensaio", 10, 24, "frase com [contato] no ensaio")]
    [InlineData("frase com zqx@98765-4321..invalid no ensaio", 10, 24, "frase com [contato] no ensaio")]
    [InlineData("98765-4321@exemplo..invalid deu erro no ensaio", 0, 18, "[contato] deu erro no ensaio")]
    [InlineData("frase com zqx-12.05.2024@exemplo..invalid no ensaio", 10, 32, "frase com [data] no ensaio")]
    [InlineData("12.05.2024@exemplo..invalid deu erro no ensaio", 0, 18, "[data] deu erro no ensaio")]
    [InlineData("98765-4321@exemplo..invalid deu erro no ensaio", 20, 27, "[contato] deu erro no ensaio")]
    [InlineData("zqx@exemplo_zqx.invalid7mar2024, fim", 16, 31, "[data] fim")]
    public void NumberOrDateThatTouchesAnOccurrenceTakesTheWholeAddress(string raw, int start, int end, string expected)
    {
        Assert.Equal(expected, Sanitized(InForce(), raw, Preserved(start, end)).Text);
        Assert.Equal(expected, Sanitized(InForce(), raw, Data(start, end)).Text);
    }

    [Theory]
    [InlineData("oi zqx@exemplo.12.05.2024 fim", 3, 7)]
    [InlineData("oi zqxzqw@12.05.2024 fim", 3, 6)]
    [InlineData("oi zqxzqw@123.456.789-09 fim", 3, 6)]
    [InlineData("oi zqxzqw@98765-4321 fim", 3, 6)]
    public void OccurrenceInAnAddressAnEarlierStepCutLeavesWithTheRestOfIt(string raw, int start, int end)
    {
        Assert.Equal("oi [dado] fim", Sanitized(InForce(), raw, Data(start, end)).Text);
    }

    /// <summary>The address the step finds by its form ends where the step says: what is glued to it stays, with an occurrence in it or not.</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid, ok", 0, 3, "[contato], ok")]
    [InlineData("zqx@exemplo.invalid,zqw ok", 0, 19, "[contato],zqw ok")]
    [InlineData("valeu!zqx@exemplo.invalid ok", 6, 9, "valeu![contato] ok")]
    [InlineData("(zqx@exemplo.invalid) ok", 1, 4, "([contato]) ok")]
    [InlineData("ver zqx@exemplo.invalid. Depois", 4, 23, "ver [contato]. Depois")]
    [InlineData("zqx@exemplo.invalid14h30 ok", 4, 11, "[contato]14h30 ok")]
    [InlineData("98765-4321/zqx@exemplo.invalid ok", 11, 14, "[contato]/[contato] ok")]
    public void AddressTheStepFindsDoesNotStretchOverWhatIsGluedToIt(string raw, int start, int end, string expected)
    {
        Assert.Equal(expected, Sanitized(InForce(), raw).Text);
        Assert.Equal(expected, Sanitized(InForce(), raw, Data(start, end)).Text);
        Assert.Equal(expected, Sanitized(InForce(), raw, Pseudonymized(start, end)).Text);
    }

    /// <summary>With no occurrence, a number or a date takes the whole address, unless no letter and no digit of it comes after: then what stays is the address itself.</summary>
    [Theory]
    [InlineData("frase com zqx.98765-4321@exemplo..invalid no ensaio", "frase com [contato] no ensaio")]
    [InlineData("frase com zqx@98765-4321..invalid no ensaio", "frase com [contato] no ensaio")]
    [InlineData("frase com 98765-4321.zqx@exemplo..invalid no ensaio", "frase com [contato] no ensaio")]
    [InlineData("frase com zqx-12.05.2024@exemplo..invalid no ensaio", "frase com [data] no ensaio")]
    [InlineData("98765-4321@exemplo..invalid deu erro no ensaio", "[contato] deu erro no ensaio")]
    [InlineData("12.05.2024@exemplo..invalid deu erro no ensaio", "[data] deu erro no ensaio")]
    [InlineData("frase com zqx.123.456@789.01 no ensaio", "frase com [documento] no ensaio")]
    [InlineData("frase com zqx.11@98765.4321 no ensaio", "frase com [contato] no ensaio")]
    [InlineData("zqx@exemplo_zqx.invalid12mar24 ok", "[data] ok")]
    [InlineData("aula@3.mar-abr, confere", "[data] confere")]
    [InlineData("oi zqx@exemplo_zqx.invalid,zqw.11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi @zqx,zqw.11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi @zqk;zqw.123.456@789.01 fim", "oi [documento] fim")]
    [InlineData("oi tod@s:zqw.11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi @zqx,zqw.12/03;11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi @zqx,zqw.7mar2024;11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi @zqx,zqw.98765-4321;11@98765.4321 fim", "oi [contato] fim")]
    [InlineData("oi zqx@exemplo_zqx.invalid,11 @98765.4321 fim", "oi zqx@exemplo_zqx.invalid,[contato] fim")]
    [InlineData("tod@s.98765-4321,ligue j\u00E1", "[contato] j\u00E1")]
    [InlineData("https://exemplo.invalid/@zqx/2024-05-12/texto.html ok", "[data] ok")]
    [InlineData("zqx@exemplo_zqx.invalid7mar2024 fim", "zqx@exemplo_zqx.invalid[data] fim")]
    [InlineData("(zqx@exemplo_zqx.invalid7mar2024), fim", "(zqx@exemplo_zqx.invalid[data]), fim")]
    [InlineData("zqx@exemplo_zqx.invalid7mar2024[data] fim", "zqx@exemplo_zqx.invalid[data][data] fim")]
    [InlineData("zqx@exemplo_zqx.invalid7mar2024;8mar2024 fim", "zqx@exemplo_zqx.invalid[data];[data] fim")]
    public void NumberOrDateLeavesTheAddressOnlyFromItsEnd(string raw, string expected)
    {
        Assert.Equal(expected, Sanitized(InForce(), raw).Text);
    }

    /// <summary>
    /// With a number or a date anywhere in an address the step does not find, and occurrences anywhere in it, what is to be removed or swapped leaves whole, and every piece that stays has its at
    /// sign.
    /// </summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void NoPieceOfAnAddressStaysWithoutItsAtSign()
    {
        var address = Gen.OneOf<string>([.. AddressTracesTests.Unseen, Address, "zqx@exemplo_zqx.invalid", "zqx@exemplo.invalid2x"]);
        var inserted = Gen.OneOf("", "12.05.2024", "7mar2024", "12/03", "98765-4321", "123.456.789-09", "12345678");
        var parted = Gen.Select(address, inserted, Gen.Int[0, 99]).Select((form, piece, at) => form.Insert(at % (form.Length + 1), piece));
        var holdingTheSign = Gen.Select(Gen.OneOf("zqx.", "zqx_zqw.", "zqx!", "zqx"), Gen.OneOf("123.456@789.01", "11@98765.4321")).Select((name, number) => name + number);
        var before = Gen.OneOf("", "", "@zqk,", "tod@s:", "zqk@exemplo_zqx.invalid;");
        var after = Gen.OneOf("", "", ",@zqk", ":tod@s", ";zqk@exemplo_zqx.invalid");
        var text = Gen.Select(Gen.Int[0, 2], parted, holdingTheSign, before, after).Select((pick, one, other, first, last) => first + (pick == 0 ? other : one) + last);
        var spot = Gen.Select(Gen.Int[0, 99], Gen.Int[1, 12], Gen.Enum<Destination>());

        PropertyRunner.FromProcess().Check(Gen.Select(text, spot.Array[0, 2]), generated =>
        {
            var (written, spots) = generated;
            if (IdentifierWords.Find(IdentifierPoints.Of(Boundaries.CodePoints(written))).Any(found => found.Marker == SanitizationMarker.Contact))
            {
                return; // the step finds this one by its form, and what is glued to it is not the address
            }

            var decided = spots.Select(one => Spot(written.Length, one.Item1, one.Item2, one.Item3)).ToArray();
            var clean = Sanitized(InForce(), $"oi {written} fim", decided);
            var swapped = Swap().Swap(new SwapRequest { Sanitized = clean.Text, Occurrences = [.. clean.Pseudonyms.Select(one => new ReferredOccurrence(one, Referent.Group(1)))] }, _ => false).Text;

            if (swapped == $"oi {written} fim" && decided.All(one => one.Destination == Destination.Preserve))
            {
                return; // nothing was to be taken and nothing was, so nothing was parted
            }

            var left = Regex.Replace(swapped["oi ".Length..^" fim".Length], @"\[(contato|documento|data|dado)\]|PESSOA_\d{8}", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
            var pieces = left.Split(' ').Where(one => one.Any(char.IsLetterOrDigit)).ToArray();
            Assert.True(pieces.SelectMany(one => one.Split(',', ';', ':')).Where(one => one.Any(char.IsLetterOrDigit)).All(one => one.Contains('@', StringComparison.Ordinal)), $"{written} -> {swapped}");
            Assert.True(pieces.All(one => pieces.Length == 1 && written.StartsWith(one, StringComparison.Ordinal)), $"{written} -> {swapped}");
            Assert.True(pieces.Length == 0 || decided.All(one => one.Destination == Destination.Preserve), $"{written} -> {swapped}");
        });
    }

    private static DecidedOccurrence Spot(int length, int start, int width, Destination destination)
    {
        var first = start % length;
        return new(new Occurrence(3 + first, 3 + Math.Min(length, first + width), OccurrenceKinds.Person, "PROPN", "obj"), destination);
    }

    private static PseudonymSwap Swap() => new(Boundaries, (inUseElsewhere, known) => new ConversationMarkers(Draws.Of(11, 22), inUseElsewhere, known));

    private static Sanitizer InForce() => Sanitizer(new IdentifierStep(Boundaries), new WrittenDateStep(Boundaries), new DestinationsStep());
}
