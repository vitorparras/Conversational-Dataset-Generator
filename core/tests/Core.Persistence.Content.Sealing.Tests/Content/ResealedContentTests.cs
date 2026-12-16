using Core.Persistence.Content;

namespace Core.Persistence.Tests.Content;

/// <summary>A text sealed again for a row that keeps its key is of the same column and domain, and opens with the key the row already stores.</summary>
public sealed class ResealedContentTests
{
    [Fact]
    public void TextSealedAgainOpensWithTheKeyTheRowKeeps()
    {
        using var custody = SyntheticCustody.Holding("texto-bruto/7/v1");
        var row = custody.Seal(ContentColumns.SanitizedText, 7, "texto sintetico do item");

        var changed = custody.Content.Reseal(ContentColumns.SanitizedText, 7, row.Key, "outro texto sintetico");

        var opened = custody.Content.Open(ContentColumns.SanitizedText, 7, changed.Envelope.Span, row.Key);
        Assert.Equal((ContentColumns.SanitizedText, 7, "outro texto sintetico"), (changed.Column, changed.DomainId, opened));
    }
}
