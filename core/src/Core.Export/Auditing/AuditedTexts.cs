using System.Text;
using System.Text.Json;
using Core.Export.Writing;

namespace Core.Export.Auditing;

/// <summary>Reads every text of a file: a residue is looked for in what the file says, not in how JSON escapes it, and two fields never join into one number.</summary>
public static class AuditedTexts
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The texts of the file, in order.</summary>
    /// <param name="file">The file as it would leave.</param>
    /// <exception cref="InvalidDataException">The file cannot be read, so nothing can be said of it.</exception>
    public static IReadOnlyList<AuditedText> Of(AuditedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            return Path.GetExtension(file.Name).ToUpperInvariant() is ".JSON" or ".JSONL" ? OfJson(file) : [new AuditedText(file.Name, 1, 0, null, Strict.GetString(file.Content.Span))];
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or DecoderFallbackException)
        {
            // The cause is left out: its message may quote the file.
            throw new InvalidDataException($"The audit cannot read the file {file.Name}.");
        }
    }

    private static List<AuditedText> OfJson(AuditedFile file)
    {
        var reader = new Utf8JsonReader(file.Content.Span, new JsonReaderOptions { AllowMultipleValues = true });
        var (texts, parts) = (new List<AuditedText>(), new List<(string Text, bool IsModel)>());
        var (record, isCode, code) = (1, false, default(string));
        var (section, field) = (default(string), default(string));
        while (reader.Read())
        {
            if (TextOf(ref reader) is { } text)
            {
                parts.Add((text, IsModel: file.Name == DatasetManifest.Name && reader is { TokenType: JsonTokenType.String, CurrentDepth: 3 } && (section, field) == ("versoes", "modelo")));
            }

            if (isCode)
            {
                code = reader.TokenType == JsonTokenType.String ? reader.GetString() : string.Empty;
            }

            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                (section, field) = reader.CurrentDepth switch
                {
                    1 => (reader.GetString(), null),
                    2 => (section, reader.GetString()),
                    _ => (section, null),
                };
            }

            isCode = reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && reader.ValueTextEquals("codigo"u8);
            if (reader.CurrentDepth == 0 && reader.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
            {
                texts.AddRange(parts.Select((part, at) => new AuditedText(file.Name, record, at, code, part.Text) { IsModel = part.IsModel }));
                parts.Clear();
                (record, code, section, field) = (record + 1, null, null, null);
            }
        }

        return texts;
    }

    /// <summary>The text of the token; a fraction is a measure, whose digits would read as a document.</summary>
    private static string? TextOf(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String or JsonTokenType.PropertyName => reader.GetString(),
        JsonTokenType.Number when reader.ValueSpan.IndexOfAny(".eE"u8) < 0 => Strict.GetString(reader.ValueSpan),
        _ => null,
    };
}
