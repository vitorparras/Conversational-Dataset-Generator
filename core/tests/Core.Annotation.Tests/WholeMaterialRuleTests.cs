namespace Core.Annotation.Tests;

/// <summary>Only a conversation, or a document of more than one part, is annotated as a whole.</summary>
public sealed class WholeMaterialRuleTests
{
    [Theory]
    [InlineData("conversation", 2, true)]
    [InlineData("document", 2, true)]
    [InlineData("conversation", 1, true)]
    [InlineData("document", 1, false)]
    [InlineData("comment", 2, false)]
    [InlineData("labeled_sequence", 2, false)]
    [InlineData(null, 2, false)]
    public void WholeIsOfTheConversationAndOfTheDocumentInParts(string? form, int parts, bool admitted) =>
        Assert.Equal(admitted, WholeMaterialRule.Admits(form, parts));
}
