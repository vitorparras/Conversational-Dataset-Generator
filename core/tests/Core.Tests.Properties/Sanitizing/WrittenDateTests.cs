using System.Globalization;
using Core.Boundary.Text;
using Core.Ingestion.Sanitizing;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Sanitizing;

/// <summary>The step that replaces the written date, over any text around it: no date planted leaves the step, the second pass finds nothing, and a text without a date is untouched.</summary>
public sealed class WrittenDateTests
{
    private const string Marker = "[data]";

    private static readonly string[] Months = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>The marks between the fields of a date, the usual and the odd, and none that shows.</summary>
    private static readonly Gen<string> Marks = Gen.OneOf("/", "-", ".", " / ", "\u2044", "\u2215", "\u2011", "\u2013", "\u2024", "\u00B7", "/\u200B", "\u2060-", " \u200D/");

    private static readonly Gen<string> Dates = Gen.Select(Gen.Int[1, 31], Gen.Int[1, 12], Gen.Int[1950, 2049], Marks, Gen.Int[0, 11], Date);

    /// <summary>What is no date: words, signal, hours, a year, prices and the days of the week.</summary>
    private static readonly Gen<string> Others = Gen.OneOf(
        SignalTexts.Of([.. SignalTexts.Kinds]).Select(sample => sample.Text),
        Gen.OneOf("ontem", "sexta-feira", "24/7", "14:30", "às 9h", "em 2024", "R$ 10.12", "R$ 1.234,56", "10 kg", "março", "dia 15", "[data]", "[documento]"));

    private static readonly Gen<string> Undated = Others.Array[1, 6].Select(pieces => string.Join(" zqx ", pieces));

    /// <summary>Digits, marks, months and markers with nothing between them, where one date can hide or uncover another.</summary>
    private static readonly Gen<string> Glued =
        Gen.OneOf("1", "3", "12", "10", "24", "7", "2024", "/", ".", "-", ":", ",", " ", "\n", "h", " de ", "março", "mar", "R$", "\u200B", "\u00B2", "[data]", "zqx", "vinte e ", "um", "'").Array[1, 14].Select(string.Concat);

    [Fact]
    [Trait("Kind", "Property")]
    public void WrittenDateNeverLeavesTheStep() =>
        PropertyRunner.FromProcess().Check(Gen.Select(Undated, Dates, Undated), generated =>
        {
            var (before, date, after) = generated;

            Assert.Equal($"{before} zqx {Marker} zqx {after}", Sanitized($"{before} zqx {date} zqx {after}"));
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void SanitizingTwiceChangesNothing() =>
        PropertyRunner.FromProcess().Check(Gen.OneOf(Glued, Gen.Select(Undated, Dates, (text, date) => $"{text} {date}")), raw =>
        {
            var once = Sanitized(raw);

            Assert.Equal(once, Sanitized(once));
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void TextWithoutDateIsUntouched() => PropertyRunner.FromProcess().Check(Undated, raw => Assert.Equal(raw, Sanitized(raw)));

    private static string Date(int day, int month, int year, string mark, int shape) => shape switch
    {
        0 => string.Create(CultureInfo.InvariantCulture, $"{day:00}{mark}{month:00}{mark}{year}"),
        1 => string.Create(CultureInfo.InvariantCulture, $"{day}{mark}{month}{mark}{year % 100:00}"),
        2 => string.Create(CultureInfo.InvariantCulture, $"{year}{mark}{month:00}{mark}{day:00}"),
        3 => string.Create(CultureInfo.InvariantCulture, $"{day:00}/{month:00}"),
        4 => string.Create(CultureInfo.InvariantCulture, $"{month:00}{mark}{year}"),
        5 => string.Create(CultureInfo.InvariantCulture, $"{day} de {Months[month - 1]}"),
        6 => string.Create(CultureInfo.InvariantCulture, $"{day} de {Months[month - 1]} de {year}"),
        7 => string.Create(CultureInfo.InvariantCulture, $"{day:00}{mark}{Months[month - 1][..3]}{mark}{year}"),
        8 => string.Create(CultureInfo.InvariantCulture, $"{month}/{year % 100:00}"),
        9 => string.Create(CultureInfo.InvariantCulture, $"{month:00}-{year % 100:00}"),
        10 => string.Create(CultureInfo.InvariantCulture, $"{Months[month - 1][..3]} {year % 100:00}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{Months[month - 1]} de {year}"),
    };

    private static string Sanitized(string raw)
    {
        var boundaries = new TextBoundaries();
        var result = new Sanitizer(new SanitizationSteps([new WrittenDateStep(boundaries)]), boundaries).Sanitize(raw, []);
        return Assert.IsType<SanitizedText>(result.Sanitized).Text;
    }
}
