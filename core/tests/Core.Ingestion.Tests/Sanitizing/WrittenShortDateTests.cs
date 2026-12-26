using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The month beside a year of two digits becomes [data], also split, and what only looks like it stays: the hour, the price, the decimal, the range beside its unit and the day of another date.</summary>
public sealed class WrittenShortDateTests
{
    private static string Replaced(string raw) => Sanitized(Sanitizer(new WrittenDateStep(Boundaries)), raw).Text;

    [Theory]
    [InlineData("3/24")]
    [InlineData("1/99")]
    [InlineData("5/13")]
    [InlineData("03-24")]
    [InlineData("12-24")]
    [InlineData("mar 24")]
    [InlineData("MAR 24")]
    [InlineData("mai 24")]
    [InlineData("set 24")]
    [InlineData("out 24")]
    [InlineData("dez 24")]
    public void ShortMonthAndYearIsReplaced(string date) => Assert.Equal("foi em [data], zqx", Replaced($"foi em {date}, zqx"));

    [Theory]
    [InlineData("3\u200B/2\u200C4")]
    [InlineData("3\u204424")]
    [InlineData("3\u221524")]
    [InlineData("3\uFF0F24")]
    [InlineData("3\u29F824")]
    [InlineData("\uFF13/\uFF12\uFF14")]
    [InlineData("3 / 24")]
    [InlineData("3 /  24")]
    [InlineData("3/\n24")]
    [InlineData("3**/**24")]
    [InlineData("03 / 24")]
    [InlineData("0\u20603-24\uFEFF")]
    [InlineData("03\u201124")]
    [InlineData("03\u201324")]
    [InlineData("03\u02D724")]
    [InlineData("03\u250024")]
    [InlineData("03 - 24")]
    [InlineData("03--24")]
    [InlineData("03//24")]
    [InlineData("03|24")]
    [InlineData("03_24")]
    [InlineData("03\\24")]
    [InlineData("m\u200Dar 2\u200B4")]
    [InlineData("mar\u00A0\u00A024")]
    [InlineData("\uFF4D\uFF41\uFF52 24")]
    public void SplitShortDateIsReplacedAlike(string date) => Assert.Equal("foi em [data] zqx", Replaced($"foi em {date} zqx").Replace("\uFEFF", "", StringComparison.Ordinal));

    [Theory]
    [InlineData("aberto 24/7, 24 / 7 e 24/7/365")]
    [InlineData("3.24, 3,24, 03.24 e 03,24")]
    [InlineData("nota 7,5/20 e 7.5/20")]
    [InlineData("3-24, 120324, 03 24, 13/24 e 3/240")]
    [InlineData("3/24h, 3/24 horas, 8/18:30 e das 8/18:30")]
    [InlineData("das 10-18, às 10-18, 10-18h, 10-18:30, 14:05-20 e das 8 a 10-18")]
    [InlineData("10-20 da noite, às dez 30, mar 24h e dez 24:30")]
    [InlineData("R$ 3/24, 3/24 reais, R$ 10-20, 10-20 reais e dez 24 reais")]
    [InlineData("5,10-19,90 e 10-19,90")]
    [InlineData("10-20 anos, 10-20 kg e 10-20%")]
    [InlineData("em 2024, 12-34-5, 1.10-20, 1,10-20 e às 3/24:30")]
    public void WhatOnlyLooksLikeAShortDateStays(string raw) => Assert.Equal(raw, Replaced(raw));

    [Theory]
    [InlineData("3/24 de março", "3/[data]")]
    [InlineData("3/24 do 5", "3/[data]")]
    [InlineData("3/25-12", "3/[data]")]
    [InlineData("3/25.12.2024", "3/[data]")]
    [InlineData("mar 12-10", "mar [data]")]
    [InlineData("3/24/5 e 3/24 / 5", "3/[data] e 3/[data]")]
    [InlineData("03-24/12/03", "03-[data]")]
    [InlineData("mar 24/12/03 e mar 24 / 5", "mar [data] e mar [data]")]
    [InlineData("3/24-5-24, mar 24-5-24 e mar 24.5.24", "3/[data], mar [data] e mar [data]")]
    [InlineData("3/24 -5-24, 03-24 - 5 - 24 e mar 24-5-2410", "3/[data], 03-[data] e mar [data]")]
    [InlineData("mar 24 / 10 reais", "[data] / 10 reais")]
    [InlineData("mar 12 03 2024", "mar [data]")]
    [InlineData("mar 10 de 2024", "mar [data]")]
    [InlineData("mar 24 de abril", "mar [data]")]
    [InlineData("mar 10, 2024", "[data]")]
    [InlineData("3/24/2024", "[data]")]
    [InlineData("3/24 - 5/24, 3/24 - 05/24 e 3/24 - 05/2024", "[data] - [data], [data] - [data] e [data] - [data]")]
    [InlineData("de 03-24 a 06-24", "de [data] a [data]")]
    [InlineData("de mar 24 a dez 24", "de [data] a [data]")]
    [InlineData("3/24,5/24 e 03-24,05-24", "[data],[data] e [data],[data]")]
    [InlineData("3/24:14h e 03-24,10h", "[data]:14h e [data],10h")]
    public void ShortDateLeavesTheOtherDateWhole(string raw, string expected) => Assert.Equal(expected, Replaced(raw));

    [Theory]
    [InlineData("nota 3/24 zqx", "nota [data] zqx")]
    [InlineData("faixa 10-20 zqx", "faixa [data] zqx")]
    [InlineData("em maio 30 pessoas", "em [data] pessoas")]
    [InlineData("no mar 24 pessoas", "no [data] pessoas")]
    public void WhatReadsAsAShortDateLeavesToo(string raw, string expected) => Assert.Equal(expected, Replaced(raw));

    [Theory]
    [InlineData("3/24:", "[data]:")]
    [InlineData("3/24,", "[data],")]
    [InlineData("3/24.", "[data].")]
    [InlineData("3 / 24 ", "[data] ")]
    [InlineData("03-24,", "[data],")]
    [InlineData("mar 24, ", "[data], ")]
    public void NoShortDateIsLeftInALongChain(string unit, string expected) =>
        Assert.Equal(string.Concat(Enumerable.Repeat(expected, 40)), Replaced(string.Concat(Enumerable.Repeat(unit, 40))));

    [Theory]
    [InlineData("3/24")]
    [InlineData("3/24/7")]
    [InlineData("3/24 de março 24")]
    [InlineData("03-24-05-24")]
    [InlineData("mar 24mar 24-12")]
    [InlineData("1,3/24,3-24.12")]
    [InlineData("3/24\u00B2/24")]
    public void ShortDateIsReadTheSameOnTheSecondPass(string raw)
    {
        var once = Replaced(raw);

        Assert.Equal(once, Replaced(once));
    }
}
