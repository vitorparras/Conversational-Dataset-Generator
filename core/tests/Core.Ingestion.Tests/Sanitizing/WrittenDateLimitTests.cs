using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>Where the date written in the text ends: what is no date stays as it came, only the date leaves what is beside it, and the second pass finds nothing the first left.</summary>
public sealed class WrittenDateLimitTests
{
    private static SanitizedText Replaced(string raw) => Sanitized(Sanitizer(new WrittenDateStep(Boundaries)), raw);

    [Theory]
    [InlineData("ontem e anteontem, amanhã de manhã")]
    [InlineData("sexta-feira ou sáb, 2ª feira")]
    [InlineData("às 14:30, 8h, 14h30 e 10:12:20")]
    [InlineData("das 10-12h, das 08.10 h")]
    [InlineData("14:10-12:30")]
    [InlineData("10/12h")]
    [InlineData("em 2024, desde 1999")]
    [InlineData("a temporada 2023/2024")]
    [InlineData("R$ 10.12 e US$10.12")]
    [InlineData("R$ 12,90 ou 1.234,56")]
    [InlineData("10.12 reais, 10.12 mil e 10.12%")]
    [InlineData("10-12 anos, 10-12 kg")]
    [InlineData("aberto 24/7")]
    [InlineData("aberto 24 / 7, sim")]
    [InlineData("aberto 24\u20447")]
    [InlineData("de 1-5, nota 9.5, 3,5")]
    [InlineData("0/5, 32/10, 7/100")]
    [InlineData("1.234.10.12.7")]
    [InlineData("dia 15, em março, no mar")]
    [InlineData("março a maio, 12 marcos")]
    [InlineData("um maio, dois de paus")]
    [InlineData("março 24h, março 14:30, março 24 horas")]
    [InlineData("8, 9, dez")]
    [InlineData("10 12")]
    [InlineData("custou 10.12€, 10.12 € e 10.12 R$")]
    [InlineData("R$: 10.12, R$   10.12 e R$ -10.12")]
    [InlineData("BRL 10.12, USD 10.12 e 10.12 BRL")]
    [InlineData("10.12 pila, 10.12 conto")]
    [InlineData("das 08.10 às 10.12")]
    [InlineData("14h10-12")]
    [InlineData("de 8/8 horas, 8/8h, 12/12 hs e 10/12 min")]
    [InlineData("aberto 24/7/365")]
    [InlineData("10-12 dias, 10-12 semanas, 10.12 litros")]
    [InlineData("R$ 10,12 de 2024")]
    [InlineData("2 do 5º andar")]
    [InlineData("em 2024 dez pessoas")]
    [InlineData("R$ 5,10-12,90 e R$ 5,10/12,90")]
    [InlineData("R$ 10.12-11.12 e R$ 10.12 a 11.12")]
    [InlineData("5,10-12,90 reais, 5,10/12,90 reais e R$ 1.234,10/12")]
    [InlineData("R$ 10/12, 10/12 reais, 10.12 GB")]
    [InlineData("R$ 10.12/11.12")]
    [InlineData("14:10/12:30, das 8:05/9:30, das 8/9:30, 14h10/12")]
    [InlineData("10.00, 00.10, 32.12, 10.13")]
    [InlineData("10 - 12 anos, 3 do 10a zqx, 08.10 da manhã, das 10.10 a 11.10")]
    [InlineData("foram 12. 03 zqx")]
    [InlineData("das 10/12:30, 12-03:30, **24**/**7** e 10.12 graus")]
    [InlineData("das 8h-10.12, das 8 a 10.12, das 10-12 e das 8:05/9:05/10:05")]
    [InlineData("12.03:12.03, 12-03:12-03 e 12/03h")]
    [InlineData("14:30 - 16:45, 8h30 - 9h15 e 14:30 - 10 - 12 anos")]
    [InlineData("14:30 - 12 - 03 reais, 14:30 - R$ 10/12 e 14:30 R$ 3,20")]
    [InlineData("14:30 - 2024, 8h30 2024 e 14:12 - 15-24")]
    public void WhatIsNotADateStays(string raw) => Assert.Equal(raw, Replaced(raw).Text);

    [Theory]
    [InlineData("12/03/2024 14:30", "[data] 14:30")]
    [InlineData("2024-03-15T14:30", "[data]T14:30")]
    [InlineData("3 de março 14:30", "[data] 14:30")]
    [InlineData("3 de março 24h", "[data] 24h")]
    [InlineData("sexta, 12/03, às 9h", "sexta, [data], às 9h")]
    [InlineData("10/12-15/12", "[data]-[data]")]
    [InlineData("10.12-15.12", "[data]-[data]")]
    [InlineData("01/02/2024-05/02/2024", "[data]-[data]")]
    [InlineData("12/03/2024\u00B9 zqx", "[data]\u00B9 zqx")]
    [InlineData("12/03\u00B2 zqx", "[data]\u00B2 zqx")]
    [InlineData("\U0001F602 12/03 \U0001F602", "\U0001F602 [data] \U0001F602")]
    [InlineData("pagou R$ 50 12/03", "pagou R$ 50 [data]")]
    [InlineData("3 de março 24 de abril", "[data] [data]")]
    [InlineData("3 de março4 de abril", "[data][data]")]
    [InlineData("12 de março1 zqx", "[data]1 zqx")]
    [InlineData("3 de março 10 da noite", "[data] 10 da noite")]
    [InlineData("3 de março 10:30", "[data] 10:30")]
    [InlineData("3 de março dois mil reais", "[data] dois mil reais")]
    [InlineData("3 de março dois mil e quinhentos", "[data] dois mil e quinhentos")]
    [InlineData("dia 12.03 R$ 50", "dia [data] R$ 50")]
    [InlineData("12/03hoje", "[data]hoje")]
    [InlineData("às 10-12 e 15.03", "às 10-12 e [data]")]
    [InlineData("12/03/2024-10-12", "[data]-[data]")]
    [InlineData("12/03,13/03", "[data],[data]")]
    [InlineData("mar/99 mar/99 mar/99", "[data] [data] [data]")]
    [InlineData("jan/24 fev/24 mar/24", "[data] [data] [data]")]
    [InlineData("3 de março-14 de abril", "[data]-[data]")]
    [InlineData("1 do um1 do um1 do um", "[data][data][data]")]
    [InlineData("dias 14,15/03", "dias 14,[data]")]
    [InlineData("12/03:14h, 12.03,14h e 12-03,10h", "[data]:14h, [data],14h e [data],10h")]
    [InlineData("12-03 - 14h e 12-03:14h", "[data] - 14h e [data]:14h")]
    [InlineData("paguei R$ 50 - 12/03", "paguei R$ 50 - [data]")]
    [InlineData("2 de 3 de março", "2 de [data]")]
    [InlineData("12 | 03, 12**/**03 e 12, 03, 2024", "[data], [data] e [data]")]
    [InlineData("12-03 - 8:30, 15-03 - 50 reais", "[data] - 8:30, [data] - 50 reais")]
    [InlineData("12-03 - 3 zqx", "[data] - 3 zqx")]
    [InlineData("dia 10/12 conto zqx", "dia [data] conto zqx")]
    [InlineData("dia 10/12 real, zqx", "dia [data] real, zqx")]
    [InlineData("paguei 50 R$ 12/03, 50\u20AC 12/03", "paguei 50 R$ [data], 50\u20AC [data]")]
    [InlineData("50 R$ - 12/03 e 50 BRL 12/03", "50 R$ - [data] e 50 BRL [data]")]
    [InlineData("dia 12/03,50 reais", "dia [data],50 reais")]
    [InlineData("às 8 de 10/12", "às 8 de [data]")]
    [InlineData("às 14h - 12-03", "às 14h - [data]")]
    [InlineData("às 14h - 12.03", "às 14h - [data]")]
    [InlineData("das 14h - 12-03, às 14:45 - 12-03", "das 14h - [data], às 14:45 - [data]")]
    [InlineData("às 14:30 - 12-03, 8h30 - 12/03/2024 e 14:10 | 03|24", "às 14:30 - [data], 8h30 - [data] e 14:10 | [data]")]
    [InlineData("8h30 - 3/2024, 14:30 - 3-2024 e 14:12 - 3 / 2024", "8h30 - [data], 14:30 - [data] e 14:12 - [data]")]
    [InlineData("14:30 - 12 - 03, 8h30 - 12 - 03 e 14:30 | 03 | 24", "14:30 - [data], 8h30 - [data] e 14:30 | [data]")]
    [InlineData("14:30 - 12 - 03 - 2024 e 8h30 - 12 / 03", "14:30 - [data] e 8h30 - [data]")]
    [InlineData("14:30 3/2024 e 8h30  3-2024", "14:30 [data] e 8h30  [data]")]
    [InlineData("14:30-3/2024 e 14:30 3 2024", "14:[data] e 14:[data]")]
    [InlineData("12/03 R$ 10/12", "[data] R$ 10/12")]
    [InlineData("ZQX4DE10ZQX", "ZQX[data]ZQX")]
    [InlineData("10.11.12.13", "[data].13")]
    [InlineData("das 25.03 a 28.03", "das [data] a [data]")]
    [InlineData("das 05.03 a 28.03 e das 28.03 a 02.04", "das [data] a [data] e das [data] a [data]")]
    [InlineData("das 12-03 a 15-03", "das [data] a [data]")]
    [InlineData("12/03 mil zqx, 12/03 dias zqx e 12/03 meses zqx", "[data] mil zqx, [data] dias zqx e [data] meses zqx")]
    public void OnlyTheDateLeaves(string raw, string expected) => Assert.Equal(expected, Replaced(raw).Text);

    [Theory]
    [InlineData("12/03:", "[data]:")]
    [InlineData("1/3:", "[data]:")]
    [InlineData("1/  3:", "[data]:")]
    [InlineData("12/24:", "[data]:")]
    [InlineData("12/03,", "[data],")]
    [InlineData("3mar", "[data]")]
    [InlineData("3 de 2024,", "[data],")]
    [InlineData("03 do 2024.", "[data].")]
    public void NoDateIsLeftInALongChain(string unit, string expected) =>
        Assert.Equal(string.Concat(Enumerable.Repeat(expected, 40)), Replaced(string.Concat(Enumerable.Repeat(unit, 40))).Text);

    /// <summary>What the whole list gives where the steps before the date read the text first.</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid12/03 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid7 de março ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid1\u200B2/03/2024 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid2 em 12/03 ok", "[contato] em [data] ok")]
    [InlineData("zqx@exemplo.invalid.12/03 ok", "[contato].[data] ok")]
    [InlineData("zqx@exemplo.invalid-12/03 ok", "[contato]-[data] ok")]
    [InlineData("zqx@exemplo.invalid.12.03 ok", "[contato].[data] ok")]
    [InlineData("zqx@exemplo.invalid\uFF0E12-03 ok", "[contato]\uFF0E[data] ok")]
    [InlineData("zqx@exemplo.invalid12-03 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid12.03 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid12.03.2024 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid2024-03-12 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid212/03 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid2000/03 ok", "[contato][data] ok")]
    [InlineData("zqx@exemplo.invalid14:30 e zqx@exemplo.invalid2, 3 vezes ok", "[contato]14:30 e [contato], 3 vezes ok")]
    [InlineData("zqx@exemplo.invalid10,50 reais e zqx@exemplo.invalid10/12 reais ok", "[contato]10,50 reais e [contato]10/12 reais ok")]
    [InlineData("zqx@exemplo.invalid\u200B.2 ok", "[contato]\u200B.2 ok")]
    [InlineData("zqx@exemplo.invalid7mar2024 ok", "zqx@exemplo.invalid[data] ok")]
    [InlineData("zqx@exemplo.invalid.jan-24 e zqx@exemplo.invalid212-03 ok", "[contato]-24 e [contato]212-03 ok")]
    [InlineData("zqx@exemplo.invalid.2 pessoas ok", "[contato].2 pessoas ok")]
    [InlineData("zqx@exemplo.invalid.14:30 e R$ 10,50 ok", "[contato].14:30 e R$ 10,50 ok")]
    [InlineData("zqx@exemplo.invalid.14h30 ok", "[contato].14h30 ok")]
    [InlineData("zqx@exemplo.invalid.10/12 reais ok", "[contato].10/12 reais ok")]
    [InlineData("zqx@exemplo.invalid2.5 ok", "[contato]2.5 ok")]
    [InlineData("zqx@1.0.0-beta.rc.1, zqx@v2.0.rc.1, zqx@v2.0.rc1.3 e zqx@1.0.rc-2 ok", "zqx@1.0.0-beta.rc.1, zqx@v2.0.rc.1, zqx@v2.0.rc1.3 e zqx@1.0.rc-2 ok")]
    [InlineData("zqx@exemplo.invalid2x, zqx@exemplo.invalid2-zqx, zqx@123.invalid.2 e zqx@.invalid ok", "zqx@exemplo.invalid2x, zqx@exemplo.invalid2-zqx, zqx@123.invalid.2 e zqx@.invalid ok")]
    [InlineData("zqx@exemplo.zqx-zqx.invalid, zqx@123.invalid ok", "[contato], [contato] ok")]
    [InlineData("zqx@exemplo.invalid2/zqx ok", "[contato]/zqx ok")]
    [InlineData("zqx@exemplo.invalid90000-0000 ok", "[contato][contato] ok")]
    [InlineData("zqx@exemplo.invalid000.000.000-01 ok", "[contato][documento] ok")]
    [InlineData("14:30 - 12 - 03 ok", "[documento] ok")]
    [InlineData("14:30 3 2024 ok", "[contato] ok")]
    [InlineData("8h30 - março de 2024 ok", "8h[data] ok")]
    public void DateBesideAnAddressOrAnHourLeavesByTheWholeList(string raw, string expected) =>
        Assert.Equal(expected, Sanitized(Sanitizer([.. StepConformance.Registered()]), raw).Text);

    /// <summary>The address leaves whole, and the hour, the price or the measure glued to it stays whole (issue 1579).</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid14h30 ok", "[contato]14h30 ok")]
    [InlineData("zqx@exemplo.invalid14H30, zqx@exemplo.invalid8h e zqx@exemplo.invalid1h30min ok", "[contato]14H30, [contato]8h e [contato]1h30min ok")]
    [InlineData("zqx@exemplo.invalid14\u200Bh30 e zqx@exemplo.invalid\uFF11\uFF14\uFF4830 ok", "[contato]14\u200Bh30 e [contato]\uFF11\uFF14\uFF4830 ok")]
    [InlineData("zqx@exemplo.invalid-14h30, zqx@exemplo.invalid--14h30 e zqx@exemplo.invalid14h-16h ok", "[contato]-14h30, [contato]--14h30 e [contato]14h-16h ok")]
    [InlineData("zqx@zqx.exemplo.invalid14h30 e zqx@exemplo.invalid14h30.2 ok", "[contato]14h30 e [contato]14h30.2 ok")]
    [InlineData("zqx@exemplo.invalid14h30zqx e zqx@exemplo.invalid14h30.zqx ok", "[contato]14h30zqx e [contato] ok")]
    [InlineData("zqx@exemplo.invalid50 reais e zqx@exemplo.invalid50reais ok", "[contato]50 reais e [contato]50reais ok")]
    [InlineData("zqx@exemplo.invalid50 R$, zqx@exemplo.invalid50% e zqx@exemplo.invalid2 mil ok", "[contato]50 R$, [contato]50% e [contato]2 mil ok")]
    [InlineData("zqx@exemplo.invalid5kg, zqx@exemplo.invalid5 kg e zqx@exemplo.invalid1,5kg ok", "[contato]5kg, [contato]5 kg e [contato]1,5kg ok")]
    [InlineData("zqx@exemplo.invalid3 quilos, zqx@exemplo.invalid30min e zqx@exemplo.invalid7m2 ok", "[contato]3 quilos, [contato]30min e [contato]7m2 ok")]
    [InlineData("zqx@exemplo.invalid14\uFF1A30 e zqx@exemplo.invalid10\uFF0C50 reais ok", "[contato]14\uFF1A30 e [contato]10\uFF0C50 reais ok")]
    [InlineData("zqx@exemplo.invalid10\uFF0F12 reais ok", "[contato]10\uFF0F12 reais ok")]
    [InlineData("zqx@exemplo.invalid1234567 reais e zqx@exemplo.invalid12345678 reais ok", "[contato]1234567 reais e [contato] reais ok")]
    [InlineData("zqx@exemplo.invalid.custa5kg ok", "[contato]5kg ok")]
    [InlineData("zqx@exemplo.invalid14-16h, zqx@exemplo.invalid8-12h e zqx@exemplo.invalid14-16 h ok", "[contato]14-16h, [contato]8-12h e [contato]14-16 h ok")]
    [InlineData("zqx@exemplo.invalid5-10kg, zqx@exemplo.invalid10-12reais e zqx@exemplo.invalid10-12 reais ok", "[contato]5-10kg, [contato]10-12reais e [contato]10-12 reais ok")]
    [InlineData("zqx@exemplo.invalid14\u201316h, zqx@exemplo.invalid14\u200B-\u200B16h e zqx@exemplo.invalid-14-16h ok", "[contato]14\u201316h, [contato]14\u200B-\u200B16h e [contato]-14-16h ok")]
    [InlineData("zqx@zqx.exemplo.invalid14-16h e zqx@exemplo.invalid123-4567kg ok", "[contato]14-16h e [contato]123-4567kg ok")]
    public void AddressLeavesAndTheHourThePriceOrTheMeasureGluedToItStays(string raw, string expected) =>
        Assert.Equal(expected, Sanitized(Sanitizer([.. StepConformance.Registered()]), raw).Text);

    /// <summary>What a number without the unit of a quantity leaves, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("zqx@zqx.exemplo.invalid2x ok", "[contato].invalid2x ok")]
    [InlineData("zqx@zqx.exemplo.invalid2-zqx ok", "[contato].invalid2-zqx ok")]
    [InlineData("zqx@exemplo.invalid2 pessoas ok", "[contato] pessoas ok")]
    [InlineData("zqx@exemplo.invalid220V e zqx@exemplo.invalid12345678kg ok", "zqx@exemplo.invalid220V e zqx@exemplo.invalid12345678kg ok")]
    [InlineData("zqx@exemplo.invalid98765-4321kg, zqx@exemplo.invalid1234-5678kg, zqx@exemplo.invalid14-h e zqx@exemplo.invalid14--16h ok", "zqx@exemplo.invalid98765-4321kg, zqx@exemplo.invalid1234-5678kg, zqx@exemplo.invalid14-h e zqx@exemplo.invalid14--16h ok")]
    [InlineData("zqx@exemplo.invalid98765\u20134321kg e zqx@exemplo.invalid12345678/4321kg ok", "[contato]\u20134321kg e [contato]/4321kg ok")]
    [InlineData("zqx@exemplo.invalid11987654321:5zqx, zqx@exemplo.invalid11987654321/zqx e zqx@exemplo.invalid14-16 pessoas ok", "[contato]:5zqx, [contato]/zqx e [contato]14-16 pessoas ok")]
    [InlineData("zqx@exemplo.invalid11987654321,5zqx, zqx@exemplo.invalid11987654321\uFF0C5zqx e zqx@exemplo.invalid1234567,5zqx ok", "[contato],5zqx, [contato]\uFF0C5zqx e [contato]1234567,5zqx ok")]
    [InlineData("zqx@1.0.rc1h, zqx@v2.0.rc1 mil, zqx@14h30, zqx@exemplo.i14h30 e zqx@exemplo.invalid2mais ok", "zqx@1.0.rc1h, zqx@v2.0.rc1 mil, zqx@14h30, zqx@exemplo.i14h30 e zqx@exemplo.invalid2mais ok")]
    public void TextGluedToAnAddressThatIsNoQuantityIsReadAsBefore(string raw, string expected) =>
        Assert.Equal(expected, Sanitized(Sanitizer([.. StepConformance.Registered()]), raw).Text);

    /// <summary>The unit only the detector of dates reads is found up to thirty-two code points after the number, those nobody sees counted, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData(31, "[contato]14")]
    [InlineData(32, "zqx@exemplo.invalid14")]
    public void HourGluedToAnAddressIsReadUpToItsLimit(int invisibles, string kept)
    {
        var rest = $"{new string('\u200B', invisibles)}h ok";

        Assert.Equal(kept + rest, Sanitized(Sanitizer([.. StepConformance.Registered()]), $"zqx@exemplo.invalid14{rest}").Text);
    }

    /// <summary>The marker hides where the address was cut: the edit tells that the longest date is the one left.</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid2024/03", 19)]
    [InlineData("zqx@exemplo.invalid212/03", 20)]
    public void AddressEndsWhereTheLongestDateBegins(string raw, int end) =>
        Assert.Equal(end, Assert.Single(new IdentifierStep(Boundaries).Edits(new StepInput(raw, []))).End);

    [Theory]
    [InlineData("000.000.000-01ZQX1234", false)]
    [InlineData("foi ref1012mar2024 zqx", true)]
    public void TextGluedToAnIdentifierIsReadFurtherByTheWholeListAlsoWithoutTheDate(string raw, bool dated)
    {
        var steps = Sanitizer([.. StepConformance.Registered().Where(step => dated || step is not WrittenDateStep)]);

        var once = Sanitized(steps, raw).Text;

        Assert.NotEqual(once, Sanitized(steps, once).Text);
    }

    [Theory]
    [InlineData("12/03/2024.10.12")]
    [InlineData("10.12:12/03/2024")]
    [InlineData("12/03/2024-10-12")]
    [InlineData("mar/24.12/03/2024")]
    [InlineData("12/03/2024/15/03/2024")]
    [InlineData("5mar6mar")]
    [InlineData("03março24março")]
    [InlineData("10mar24dez e")]
    [InlineData("primeiro5mar12.10~10")]
    [InlineData("3 anos,12-10\u2460mar/")]
    [InlineData("10/13\u00B2/12R$")]
    [InlineData("março5.2024\u2460dez.")]
    [InlineData("mar03mar3março kg")]
    public void DateBesideAnotherIsReadTheSameOnTheSecondPass(string raw)
    {
        var once = Replaced(raw).Text;

        Assert.Equal(once, Replaced(once).Text);
    }
}
