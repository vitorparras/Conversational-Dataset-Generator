using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>What the audit reads in a sanitized text: the dates the step leaves by choice, the holidays and the years, each once and by its place.</summary>
public sealed class ResidueFormsTests
{
    [Theory]
    [InlineData("foi 12 03", "12 03")]
    [InlineData("foi 12, março", "12, março")]
    [InlineData("foi 12,03 e 12;03", "12,03|12;03")]
    [InlineData("foi 12 : 03 e 31:03", "12 : 03|31:03")]
    [InlineData("foi 12..03", "12..03")]
    [InlineData("foi 120324 e 12032024", "120324")]
    [InlineData("foi 3-24", "3-24")]
    [InlineData("R$ 200 - 12-03", "12-03")]
    [InlineData("[data] R$ 10/12", "10/12")]
    [InlineData("12/03 R$ 10/12", "12/03|10/12")]
    [InlineData("são 12.03 dias", "12.03")]
    [InlineData("às 12.03", "12.03")]
    [InlineData("das 10.03 a 12.03", "10.03|12.03")]
    [InlineData("foi 12/03h", "12/03")]
    [InlineData("foi 12\n03", "12\n03")]
    [InlineData("nos dias 3 e 4 de março", "3 e |4 de março")]
    [InlineData("nos dias 3, 5 e [data]", "3, 5 e ")]
    [InlineData("12 march, march 12th e 3 de enero", "12 march|march 12th|3 de enero")]
    [InlineData("12/iii e 3 de xii", "12/iii|3 de xii")]
    [InlineData("3 de marso, 3 de setenbro e 3 de feverero", "3 de marso|3 de setenbro|3 de feverero")]
    public void DateTheStepLeavesIsFound(string text, string expected) => Assert.Equal(expected.Split('|'), Found(text, ResidueKind.Date));

    [Theory]
    [InlineData("foi zqx@exemplo.invalid14h30 ok")]
    [InlineData("foi zqx@exemplo.invalid-14h30 ok")]
    [InlineData("foi zqx@exemplo.invalid5kg ok")]
    [InlineData("foi zqx@exemplo.invalid14-16h ok")]
    [InlineData("foi zqx@exemplo.invalid50 reais ok")]
    [InlineData("foi zqx@exemplo.invalid14\uFF1A30 ok")]
    public void AddressBeforeAnHourAPriceOrAMeasureIsFound(string text) => Assert.Equal(["zqx@exemplo.invalid"], Found(text, ResidueKind.Contact));

    /// <summary>Eight digits joined by a colon are a document to the step of the identifiers before they are two dates.</summary>
    [Fact]
    public void TwoDatesJoinedByAColonAreFoundAsADocument() =>
        Assert.Equal(["12.03:12.03", "12-03:12-03"], Found("zqx 12.03:12.03 e 12-03:12-03", ResidueKind.Document));

    [Theory]
    [InlineData("january february march april may june july august september october november december")]
    [InlineData("enero febrero marzo abril mayo junio julio agosto septiembre octubre noviembre diciembre")]
    [InlineData("jan feb mar apr may jun jul aug sep sept oct nov dec")]
    [InlineData("janeirro feverero marso abrill junhoo julhio agostto setenbro outubru otubro novenbro dezenbro")]
    [InlineData("i ii iii iv v vi vii viii ix x xi xii")]
    public void EveryMonthOfTheListsIsRead(string months) =>
        Assert.All(months.Split(' '), month => Assert.Equal([$"3 de {month}"], Found($"foi 3 de {month}.", ResidueKind.Date)));

    [Theory]
    [InlineData("natal|réveillon|reveillon|ano novo|ano-novo|carnaval|quarta de cinzas|quarta-feira de cinzas|semana santa|sexta santa|sexta-feira santa|páscoa|pascoa")]
    [InlineData("tiradentes|corpus christi|finados|consciência negra|proclamação da república|nossa senhora aparecida|são joão|sao joao|festa junina|festas juninas")]
    [InlineData("eleição|eleições|copa do mundo|black friday|halloween|christmas")]
    [InlineData("dia do trabalho|dia do trabalhador|dia das mães|dia da mãe|dia dos pais|dia das crianças|dia dos namorados|dia da mulher|dia da independência")]
    [InlineData("dia de reis|dia da bandeira|dia do professor|dia dos professores")]
    public void EveryHolidayOfTheListIsRead(string holidays) =>
        Assert.All(holidays.Split('|'), holiday => Assert.Equal([holiday], Found($"foi no {holiday}.", ResidueKind.Holiday)));

    [Theory]
    [InlineData("no Natal e na véspera de ano-novo", "Natal|ano-novo")]
    [InlineData("na Páscoa, no carnaval e na sexta-feira santa", "Páscoa|carnaval|sexta-feira santa")]
    [InlineData("no dia das mães e em Corpus Christi", "dia das mães|Corpus Christi")]
    public void HolidayIsFound(string text, string expected) => Assert.Equal(expected.Split('|'), Found(text, ResidueKind.Holiday));

    [Theory]
    [InlineData("em 2024, desde 1999", "2024|1999")]
    [InlineData("em dois mil e vinte", "dois mil e vinte")]
    [InlineData("no ano de 99 e em '98", "99|98")]
    public void YearAloneIsFound(string text, string expected) => Assert.Equal(expected.Split('|'), Found(text, ResidueKind.Year));

    [Theory]
    [InlineData("às 14:30, 8h e 10:12:20")]
    [InlineData("R$ 12,10 ou 12,10 reais")]
    [InlineData("2 mais 2, 3 maiores e 10 marcos")]
    [InlineData("dia 15, sexta-feira, no mar")]
    [InlineData("natalino, 1.999 e 2,2024")]
    [InlineData("PESSOA_12032024, LUGAR_00001999 e [data]")]
    public void WhatIsNoTraceIsNotFound(string text) => Assert.Empty(new ResidueForms(Boundaries).Find(text));

    [Fact]
    public void WordsCarryThePlaceAndThePlainWriting()
    {
        var words = new ResidueForms(Boundaries).Words("\U0001F602 \u200BZq\u200Bxá\u200B, ＡＢ1 PESSOA_12345678 [dado]");

        Assert.Equal([(3, 8, true, "zqxa"), (11, 13, true, "ab"), (13, 14, false, "1")], words.Select(word => (word.Start, word.End, word.Spaced, word.Text)));
    }

    /// <summary>Only the marker of a contact counts, with nothing but spaces and signs between; another marker, a letter or a digit is something else.</summary>
    [Theory]
    [InlineData("zqx [contato] zqw", true, false, false, true)]
    [InlineData("zqx[contato]zqw", true, false, false, true)]
    [InlineData("zqx\u200B, [contato]\n\u2014\U0001F602zqw", true, false, false, true)]
    [InlineData("zqx \uFFFD [contato] \uFFFD zqw", true, false, false, true)]
    [InlineData("zqx \uFFFE zqw", false, false, false, false)]
    [InlineData("[contato] zqx zqw [contato]", false, true, true, false)]
    [InlineData("zqx [data] [contato] [data] zqw", false, false, false, false)]
    [InlineData("zqx PESSOA_12345678 zqw", false, false, false, false)]
    [InlineData("zqx [documento] zqw", false, false, false, false)]
    [InlineData("zqx zqw", false, false, false, false)]
    public void WordSaysWhetherAContactWasBesideIt(string text, bool firstBefore, bool firstAfter, bool secondBefore, bool secondAfter)
    {
        var words = new ResidueForms(Boundaries).Words(text);

        Assert.Equal([("zqx", firstBefore, firstAfter), ("zqw", secondBefore, secondAfter)], words.Select(word => (word.Text, word.IsBeforeContact, word.IsAfterContact)));
    }

    private static IEnumerable<string> Found(string text, ResidueKind kind) =>
        new ResidueForms(Boundaries).Find(text).Where(span => span.Kind == kind).Select(span => Boundaries.Span(text, span.Start, span.End));
}
