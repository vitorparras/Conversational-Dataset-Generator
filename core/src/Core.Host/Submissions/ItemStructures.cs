using Core.Ingestion;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>
/// Where each item of a material stands in it (issue 126), written with the item so that the reading shows the material in its shape: the message by its position in the time of the
/// conversation, the message it answers, its instant and its author as the marker the swap drew, never the name; the comment by its instant; any other text by its position.
/// </summary>
internal static class ItemStructures
{
    /// <summary>The structure of the text at the position given of the material accepted.</summary>
    /// <param name="material">The material as the conference accepted it.</param>
    /// <param name="position">The position of the text among the texts of the material.</param>
    /// <param name="drawn">The swap of the text, whose map holds the marker of the author of a message.</param>
    /// <exception cref="InvalidOperationException">The map of a message holds no marker for its author.</exception>
    internal static ItemStructure Of(Material material, int position, Pseudonymized drawn) => material switch
    {
        Conversation conversation => Spoken(position, conversation.Messages[position], drawn),

        // The comment keeps its author out of the clear: the norm names the author of a message (docs/privacy/001), the ingestion draws no marker for whoever comments
        // (MaterialTexts.AuthorsOf), and the comment is left to a decision of the product.
        Comment comment => new ItemStructure(0, SaidAt: comment.Instant),
        _ => new ItemStructure(position),
    };

    private static ItemStructure Spoken(int position, Message message, Pseudonymized drawn)
    {
        var author = Referent.Author(message.Author);
        var marker = drawn.Entries.FirstOrDefault(entry => entry.Referent == author)
            ?? throw new InvalidOperationException("The map of a message holds no marker for its author.");
        return new ItemStructure(position, message.RepliesTo, message.Instant, marker.Marker.Text);
    }
}
