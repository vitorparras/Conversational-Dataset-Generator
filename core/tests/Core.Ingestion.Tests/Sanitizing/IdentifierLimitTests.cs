using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// Where the removal of identifiers stops: a document a line break splits leaves after its name, and the forms a list, a quantity or a code also takes stay, each by the criterion of requirement
/// 004 or 005 it names (issue 861). Every number here is synthetic.
/// </summary>
public sealed class IdentifierLimitTests
{
    private static string Removed(string raw) => Sanitized(Sanitizer(new IdentifierStep(Boundaries)), raw).Text;

    /// <summary>A line break is spacing, and to split is not to hide (requirement 004, first and second criteria).</summary>
    [Theory]
    [InlineData("CPF 100.200.\n300-00 ok", "CPF [documento] ok")]
    [InlineData("CPF 100.200.300-\r\n00 ok", "CPF [documento] ok")]
    [InlineData("CPF 100\n200\n300\n00 ok", "CPF [documento] ok")]
    [InlineData("CNPJ 10.200.300/\n0001-00 ok", "CNPJ [documento] ok")]
    [InlineData("RG 10.200.\n300-0 ok", "RG [documento] ok")]
    [InlineData("PIS 100.20030\n.00-0 ok", "PIS [documento] ok")]
    [InlineData("IMEI 00-000000-\n000000-1 ok", "IMEI [documento] ok")]
    [InlineData("CPF 100.200.\n300-00;7 ok", "CPF [documento];7 ok")]
    [InlineData("CPF 100.200.\u2028300-00 ok", "CPF [documento] ok")]
    [InlineData("CPF 100\n200\n300\n00\n200\n300\n1 ok", "CPF [documento]\n200\n300\n1 ok")]
    [InlineData("cpf: 100.200.\n300-00 ok", "cpf: [documento] ok")]
    [InlineData("CPF nº 100.200.\n300-00 ok", "CPF nº [documento] ok")]
    [InlineData("CPF n.º 100.200.\n300-00 ok", "CPF n.º [documento] ok")]
    [InlineData("CPF n. 100.200.\n300-00 ok", "CPF n. [documento] ok")]
    [InlineData("CPF no 100.200.\n300-00 ok", "CPF no [documento] ok")]
    [InlineData("CPF número 100.200.\n300-00 ok", "CPF número [documento] ok")]
    [InlineData("CPF numero 100.200.\n300-00 ok", "CPF numero [documento] ok")]
    [InlineData("CPF\n100.200.\n300-00 ok", "CPF\n[documento] ok")]
    [InlineData("CPF\r\n100.200.\n300-00 ok", "CPF\r\n[documento] ok")]
    [InlineData("CPF/MF nº 100.200.\n300-00 ok", "CPF/MF nº [documento] ok")]
    [InlineData("C.P.F. 100.200.\n300-00 ok", "C.P.F. [documento] ok")]
    [InlineData("CPF sob o nº 100.200.\n300-00 ok", "CPF sob o nº [documento] ok")]
    [InlineData("CPF ①⓪⓪\n②⓪⓪\n③⓪⓪\n⓪⓪\n②⓪⓪\n③⓪⓪\n① ok", "CPF [documento]\n②⓪⓪\n③⓪⓪\n① ok")]
    [InlineData("C​PF ㅤ100.200.\n300-00 ok", "C​PF ㅤ[documento] ok")]
    public void DocumentSplitByALineBreakLeaves(string raw, string expected) => Assert.Equal(expected, Removed(raw));

    /// <summary>The identifier a line writes whole leaves whole, whatever the line before it ends in (requirement 004, first criterion).</summary>
    [Theory]
    [InlineData("CPF 100, 200, 300\n00;90000;0000 ok", "CPF 100, 200, 300\n[contato] ok")]
    [InlineData("CPF 100, 200, 300\n10;200;300;0001;00 ok", "CPF 100, 200, 300\n[documento] ok")]
    public void IdentifierOnItsOwnLineLeavesWholeAfterALineOfNumbers(string raw, string expected) => Assert.Equal(expected, Removed(raw));

    /// <summary>Lines whose groups are no document's hold nothing to remove (requirement 004, fourth criterion).</summary>
    [Theory]
    [InlineData("CPF 100.2\n00.300 ok")]
    [InlineData("anos\n2019\n2020\n2021\n2022\nfim")]
    [InlineData("liga 00\n90000\n0000 ok")]
    [InlineData("liga 00\u202890000\u20280000 ok")]
    [InlineData("R$ 100\n200\n300\n10 ok")]
    [InlineData("CPF 100\n200\n300\n10 kg")]
    public void NumbersOnLinesThatFormNoDocumentStay(string raw) => Assert.Equal(raw, Removed(raw));

    /// <summary>
    /// Without the name of a document right before them, past no end of sentence nor blank line, the groups of one on two lines are common text (requirement 004, fourth
    /// criterion).
    /// </summary>
    [Theory]
    [InlineData("frete 123.456\n789,10 ok")]
    [InlineData("notas 100\n200\n300\n10 ok")]
    [InlineData("CPF em dia, frete 123.456\n789,10 ok")]
    [InlineData("CPF em dia, frete nº 123.456\n789,10 ok")]
    [InlineData("CPF 7, frete 123.456\n789,10 ok")]
    [InlineData("123.456\n789,10 ok")]
    [InlineData("Informe o CPF.\n\n123.456\n789,10 ok")]
    [InlineData("Informe o CPF. 123.456\n789,10 ok")]
    [InlineData("Informe o CPF\n\n123.456\n789,10 ok")]
    [InlineData("Informe o CPF\r\n\r\n123.456\n789,10 ok")]
    public void NumbersOnTwoLinesWithoutTheNameOfADocumentStay(string raw) => Assert.Equal(raw, Removed(raw));

    /// <summary>A postal code leaves by its eight digits, and the number that opens the next line is not joined to it (requirement 004, fourth criterion).</summary>
    [Fact]
    public void NumberThatOpensTheLineAfterAPostalCodeStays() => Assert.Equal("CEP [documento]\n1. ok", Removed("CEP 10.200-300\n1. ok"));

    /// <summary>With two groups fused, a document is not recognizable apart from a list of values (requirement 004, first and fourth criteria).</summary>
    [Theory]
    [InlineData("CPF 100;200300;00 ok")]
    [InlineData("valores 100, 200, 30000 ok")]
    public void DocumentAListSplitsWithTwoGroupsFusedStays(string raw) => Assert.Equal(raw, Removed(raw));

    /// <summary>The end of an item between its groups makes a telephone a list of numbers (requirement 004, first and fourth criteria).</summary>
    [Fact]
    public void TelephoneSplitByTheEndOfAnItemStays()
    {
        const string raw = "liga 00; 90000; 0000 ok";

        Assert.Equal(raw, Removed(raw));
    }

    /// <summary>Split into more groups than its own, a document is not recognizable apart from a list (requirement 004, first and fourth criteria).</summary>
    [Theory]
    [InlineData("CPF 100;200;300;0;0 ok")]
    [InlineData("CPF 1;0;0;2;0;0;3;0;0;0;0 ok")]
    public void DocumentAListSplitsIntoMoreGroupsThanItsLayoutStays(string raw) => Assert.Equal(raw, Removed(raw));

    /// <summary>A list of numbers before a unit is a list of quantities, which identify no one (requirement 004, fourth criterion).</summary>
    [Theory]
    [InlineData("CPF 100;200;300;00 m ok")]
    [InlineData("CPF 100;200;300;00 t ok")]
    [InlineData("CPF 100;200;300;00 mil ok")]
    public void DocumentAListSplitsBeforeAUnitStays(string raw) => Assert.Equal(raw, Removed(raw));

    /// <summary>A number between two letters is part of a code, which is no closed form of identifier (requirement 004, fourth criterion).</summary>
    [Theory]
    [InlineData("código x10020030000y ok")]
    [InlineData("código x100.200.300-00y ok")]
    public void NumberGluedToALetterOnEachSideStays(string raw) => Assert.Equal(raw, Removed(raw));
}
