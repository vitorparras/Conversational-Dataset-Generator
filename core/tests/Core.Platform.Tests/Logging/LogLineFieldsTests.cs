using Core.Platform.Logging;
using Microsoft.Extensions.Logging;

namespace Core.Platform.Tests.Logging;

/// <summary>
/// The message is rebuilt from its template with each placeholder filled by what the line may show of its field: a declared field, a number, an enumeration or nothing shows; the text
/// of a field the platform does not declare is erased; and what is not a placeholder is copied as it is.
/// </summary>
public sealed class LogLineFieldsTests
{
    private const string Marker = "ZQX-TEXTO-0107";
    private const string Template = "{OriginalFormat}";

    [Theory]
    [InlineData("a {Step} b", "a s b")]
    [InlineData("{Step}", "s")]
    [InlineData("{step}", "s")]
    [InlineData("a {Texto} b", "a  b")]
    [InlineData("{Count}", "3")]
    [InlineData("{Count,5}", "3")]
    [InlineData("{Count:D2}", "3")]
    [InlineData("{Nivel}", "Warning")]
    [InlineData("[{Nada}]", "[]")]
    [InlineData("[{Detail}]", "[]")]
    [InlineData("[{Ausente}]", "[]")]
    [InlineData("{{Step}}", "{s}")]
    [InlineData("{a{Step}", "{as")]
    [InlineData("xy} {Step}", "xy} s")]
    [InlineData("{} {,5} {:x}", "{} {,5} {:x}")]
    [InlineData("{Step", "{Step")]
    [InlineData("fim {", "fim {")]
    public void EachPlaceholderIsFilledWithWhatTheLineMayShowOfItsField(string template, string erased) =>
        Assert.Equal(erased, new LogLineFields(Fields(template)).Erased());

    [Fact]
    public void LineWithNoTemplateHasAnEmptyMessage() =>
        Assert.Equal(string.Empty, new LogLineFields([new("Step", "s")]).Erased());

    [Fact]
    public void MessageIsWrittenAsFormattedOnlyWhenEveryFieldMayBeShown()
    {
        Assert.True(new LogLineFields([new("Step", "s"), new("Count", 3), new(Template, "{Step} {Count}")]).AllShown);
        Assert.False(new LogLineFields([new("Step", "s"), new("Texto", Marker), new(Template, "{Step} {Texto}")]).AllShown);
    }

    [Theory]
    [InlineData("Texto", Marker, false)]
    [InlineData("Step", Marker, true)]
    [InlineData("step", Marker, true)]
    [InlineData("Count", 3, true)]
    [InlineData("Nivel", LogLevel.Warning, true)]
    [InlineData("Nada", null, true)]
    public void FieldIsShownWhenDeclaredOrWhenItsValueHoldsNoText(string key, object? value, bool shown) =>
        Assert.Equal(shown, LogFields.Shows(key, value));

    [Theory]
    [InlineData("Address")]
    [InlineData("Check")]
    [InlineData("Commit")]
    [InlineData("ContractVersion")]
    [InlineData("CoreVersion")]
    [InlineData("Current")]
    [InlineData("Detail")]
    [InlineData("Failure")]
    [InlineData("FailureType")]
    [InlineData("File")]
    [InlineData("Installation")]
    [InlineData("ItemId")]
    [InlineData("Kind")]
    [InlineData("LanguageServiceVersion")]
    [InlineData("LastRecoveryTest")]
    [InlineData("ModelVersion")]
    [InlineData("Network")]
    [InlineData("Reason")]
    [InlineData("Reference")]
    [InlineData("Registered")]
    [InlineData("Role")]
    [InlineData("SchemaVersion")]
    [InlineData("Sequences")]
    [InlineData("SqlState")]
    [InlineData("Step")]
    [InlineData("Table")]
    [InlineData("Where")]
    [InlineData("WorkingTree")]
    public void TextOfEachDeclaredFieldIsShown(string key) =>
        Assert.True(LogFields.Shows(key, Marker));

    private static KeyValuePair<string, object?>[] Fields(string template) =>
    [
        new("Step", "s"),
        new("Texto", Marker),
        new("Count", 3),
        new("Nivel", LogLevel.Warning),
        new("Nada", null),
        new("Detail", new BlankText()),
        new(Template, template),
    ];

    /// <summary>A value whose text is none at all: the conversion asks it for its text with no format, and the format is what it answers.</summary>
    private sealed class BlankText : IFormattable
    {
        string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format!;
    }
}
