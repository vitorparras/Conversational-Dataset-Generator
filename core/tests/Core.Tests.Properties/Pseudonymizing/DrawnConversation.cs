using System.Text;
using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using CsCheck;

namespace Core.Tests.Properties.Pseudonymizing;

/// <summary>A conversation made of names only, grouped as the service groups them: in one conversation the same name of the same kind is the same referent, and the name of an author is a person.</summary>
/// <param name="Messages">The messages, in order.</param>
internal sealed record DrawnConversation(IReadOnlyList<DrawnMessage> Messages)
{
    private static readonly TextBoundaries Boundaries = new();

    /// <summary>The few names every conversation of a case draws from, so that the same person and the same place are in all of them.</summary>
    internal static readonly Gen<string[]> Names =
        Gen.String[Gen.Char['a', 'z'], 1, 12].Array[2, 5].Select(words => words.Select(word => $"ZQX{word}").Distinct(StringComparer.Ordinal).ToArray());

    /// <summary>A conversation whose first message, by the first name, mentions every name as a person, and whose others mention any of them as anything.</summary>
    /// <param name="names">The names of the case.</param>
    internal static Gen<DrawnConversation> Of(string[] names)
    {
        var name = Gen.OneOf(names);
        var mention = Gen.Select(name, Gen.OneOf(OccurrenceKinds.Person, OccurrenceKinds.Location, OccurrenceKinds.Organization), (word, kind) => new DrawnMention(word, kind));
        var first = new DrawnMessage(names[0], [.. names.Select(word => new DrawnMention(word, OccurrenceKinds.Person))]);
        return Gen.Select(name, mention.Array[0, 4], (author, mentions) => new DrawnMessage(author, mentions)).Array[0, 5]
            .Select(others => new DrawnConversation([first, .. others]));
    }

    /// <summary>The request of each message, with the referent of each mention.</summary>
    internal IReadOnlyList<SwapRequest> Requests()
    {
        var groups = Messages.SelectMany(message => message.Mentions.Append(new DrawnMention(message.Author, OccurrenceKinds.Person))).Distinct().ToList();
        AuthorGroup[] authors = [.. Messages.Select(message => message.Author).Distinct(StringComparer.Ordinal)
            .Select(author => new AuthorGroup(author, groups.IndexOf(new DrawnMention(author, OccurrenceKinds.Person))))];
        return [.. Messages.Select(message => RequestOf(message, mention => groups.IndexOf(mention), authors))];
    }

    private static SwapRequest RequestOf(DrawnMessage message, Func<DrawnMention, int> groupOf, AuthorGroup[] authors)
    {
        var text = new StringBuilder(DrawnMessage.Opening);
        var occurrences = new List<ReferredOccurrence>();
        foreach (var mention in message.Mentions)
        {
            var start = Boundaries.CodePointCount(text.ToString());
            _ = text.Append(mention.Name);
            var found = new Occurrence(start, start + Boundaries.CodePointCount(mention.Name), mention.Kind, "PROPN", "obj");
            occurrences.Add(MentionReferents.Refer(new DecidedOccurrence(found, Destination.Pseudonymize) { Group = groupOf(mention) }, authors));
            _ = text.Append(DrawnMessage.Between);
        }

        return new SwapRequest { Sanitized = text.ToString(), Occurrences = occurrences, Author = message.Author };
    }
}
