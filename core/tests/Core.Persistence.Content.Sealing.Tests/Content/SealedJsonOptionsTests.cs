using System.Text.Json;
using Core.Persistence.Content;

namespace Core.Persistence.Tests.Content;

/// <summary>Each option of the sealed occurrences and of the sealed entries of a map, on options built at the call, since the ones they are written with are built once per process.</summary>
public sealed class SealedJsonOptionsTests
{
    [Theory]
    [InlineData(/*lang=json,strict*/ """{"Start":1,"OriginalText":"a","Extra":1}""")]
    [InlineData(/*lang=json,strict*/ """{"Start":1}""")]
    [InlineData(/*lang=json*/ """{"Start":1,"Start":2,"OriginalText":"a"}""")]
    public void OccurrenceWithAnUnknownMissingOrRepeatedFieldIsRefused(string json) =>
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SealedProbe>(json, OccurrenceJson.Create()));

    [Fact]
    public void OccurrenceWithEveryFieldOnceIsRead() =>
        Assert.Equal(new SealedProbe(1, "a"), JsonSerializer.Deserialize<SealedProbe>(/*lang=json,strict*/ """{"Start":1,"OriginalText":"a"}""", OccurrenceJson.Create()));

    [Fact]
    public void EntriesOfTheMapAreWrittenInSnakeCase() =>
        Assert.Equal(/*lang=json,strict*/ """{"start":1,"original_text":"a"}""", JsonSerializer.Serialize(new SealedProbe(1, "a"), MapEntryJson.Create()));
}

internal sealed record SealedProbe(int Start, string OriginalText);
