using Core.Ingestion.Pseudonymizing;

namespace Core.Tests.Properties.Pseudonymizing;

/// <summary>A message: who wrote it and the names it mentions, in order, each followed by a word.</summary>
internal sealed record DrawnMessage(string Author, IReadOnlyList<DrawnMention> Mentions)
{
    /// <summary>What the text starts with, beyond the basic plane so that a code point is not a character.</summary>
    internal const string Opening = "\U0001F600 ";

    internal const string Between = " disse ";

    /// <summary>The text with each name written as given.</summary>
    internal string Written(Func<DrawnMention, string> write) => Opening + string.Concat(Mentions.Select(mention => write(mention) + Between));

    /// <summary>The kind of the marker of a mention.</summary>
    internal static MarkerKind KindOf(DrawnMention mention) => MarkerKinds.Of(mention.Kind)!.Value;
}
