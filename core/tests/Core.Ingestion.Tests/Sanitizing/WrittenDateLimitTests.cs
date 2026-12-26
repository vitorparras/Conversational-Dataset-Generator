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
    [InlineData("0/5, 32/10, 5/13, 7/100")]
    [InlineData("1.234.10.12.7")]
    [InlineData("dia 15, em março, no mar")]
    [InlineData("março a maio, 12 marcos")]
    [InlineData("um maio, dois de paus")]
    [InlineData("no mar 24 zqx")]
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
    public void OnlyTheDateLeaves(string raw, string expected) => Assert.Equal(expected, Replaced(raw).Text);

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
