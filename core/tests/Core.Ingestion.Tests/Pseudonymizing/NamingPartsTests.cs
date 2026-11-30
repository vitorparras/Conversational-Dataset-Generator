using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The parts the naming of issue 958 passes around: the author of a message is the original of the first author entry of its map, and none without one; a service that did not
/// answer refuses nothing; written out, no part says a name, only its counts, kinds, ids and markers.
/// </summary>
public sealed class NamingPartsTests
{
    [Fact]
    public void AuthorOfAMessageIsTheOriginalOfTheFirstAuthorEntryOfItsMap()
    {
        var message = new MessageText(1, 0, FirstRaw, null, [AnaEntry, new("PESSOA_3", MarkerKind.Person, "ZqxCaio", true), new("PESSOA_4", MarkerKind.Person, "ZqxDudu", true)]);

        Assert.Equal("ZqxCaio", message.Author);
    }

    [Fact]
    public void MessageWithNoAuthorEntryHasNoAuthor()
    {
        var message = new MessageText(1, 0, FirstRaw, null, [AnaEntry]);

        Assert.Null(message.Author);
    }

    [Fact]
    public void OutcomeOfAServiceThatDidNotAnswerHoldsNoNamesAndRefusesNothing()
    {
        Assert.Equal(new NamingOutcome(null, false), NamingOutcome.Unanswered);
    }

    [Fact]
    public void WrittenOutThePartsOfTheNamingNeverSayAName()
    {
        string[] written =
        [
            Own.ToString(),
            AnaEntry.ToString(),
            new OriginalOfKind("ZqxAna", MarkerKind.Place).ToString(),
            new ConversationNames(new Dictionary<OriginalOfKind, string> { [Ana] = AnaMarker }, new Dictionary<OriginalOfKind, int>()).ToString(),
            new MessageFacts(1, [new NamedMention(4, 3, AnaMarker, MarkerKind.Person)], new HashSet<MarkerKind> { MarkerKind.Place }, true).ToString(),
        ];

        Assert.Equal(
            [
                "MessageText { ItemId = 2, Position = 1 }",
                "MessageEntry { Marker = PESSOA_7 }",
                "OriginalOfKind { Kind = Place }",
                "ConversationNames { Shared = 1, NewGroups = 0 }",
                "MessageFacts { ItemId = 1, Named = 1, Orphans = 1, Unknown = True }",
            ],
            written);
        Assert.DoesNotContain(written, text => text.Contains("Zqx", StringComparison.Ordinal));
    }
}
