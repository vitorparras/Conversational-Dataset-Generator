using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// What the naming keeps of a message of a conversation under the answer of the service (issue 958): its author, with the group the service gives the author's name and the digest
/// of that name; the marker its map gives each mention, the entry of a mention before the author's; and the kinds of the names its map holds that its text no longer shows. A
/// message never decided, or that the answer does not pair, is unknown.
/// </summary>
public sealed class MessageFactsTests
{
    private const string Raw = "oi ZqxAna e ZqxBeto";

    private const string Caio = "ZqxCaio";

    private const string CaioMarker = "PESSOA_3";

    private static readonly ItemAnalysisResponse Answer = new(
        [new GroupedOccurrence(0, 3, 9, OccurrenceKinds.Person, "PROPN", "nsubj", 4), new GroupedOccurrence(0, 12, 19, OccurrenceKinds.Person, "PROPN", "conj", 5)],
        [new AuthorGroup(Caio, 6)],
        ModelVersion: null);

    private static readonly MessageEntry CaioEntry = new(CaioMarker, MarkerKind.Person, Caio, true);

    [Fact]
    public void MessageNeverDecidedIsUnknownAndNamesNothing()
    {
        var facts = MessageFacts.Of(new MessageText(1, 0, Raw, null, [CaioEntry, AnaEntry]), Answer, (Steps, Swap));

        Assert.Equal((true, 0, 0), (facts.Unknown, facts.Named.Count, facts.Orphans.Count));
    }

    [Fact]
    public void MessageReadUnderTheAnswerIsKnown()
    {
        var facts = FactsOf(CaioEntry, AnaEntry);

        Assert.False(facts.Unknown);
    }

    [Fact]
    public void AuthorIsTheAuthorEntryWithTheGroupOfItsNameAndItsDigest()
    {
        var facts = FactsOf(AnaEntry, CaioEntry);

        Assert.Equal(new AuthorFacts(6, CaioMarker, MessageFacts.NameDigest(Caio, new TextBoundaries())), facts.Author);
    }

    [Fact]
    public void MapWithNoAuthorEntryGivesNoAuthor()
    {
        var facts = FactsOf(AnaEntry);

        Assert.Null(facts.Author);
    }

    [Fact]
    public void MentionTakesTheMarkerTheMapGivesItsName()
    {
        var facts = FactsOf(CaioEntry, AnaEntry);

        Assert.Equal(new NamedMention(4, 3, AnaMarker, MarkerKind.Person), Assert.Single(facts.Named));
    }

    [Fact]
    public void EntryOfTheMentionComesBeforeTheEntryOfTheAuthorOfTheSameName()
    {
        var facts = FactsOf(new MessageEntry(CaioMarker, MarkerKind.Person, "ZqxAna", true), AnaEntry);

        Assert.Equal(AnaMarker, Assert.Single(facts.Named).Marker);
    }

    [Fact]
    public void OrphansAreTheKindsOfTheNamesTheMapHoldsAndTheTextNoLongerShows()
    {
        var facts = FactsOf(CaioEntry, AnaEntry, new MessageEntry("LUGAR_2", MarkerKind.Place, "ZqxLapa", false));

        Assert.Equal(MarkerKind.Place, Assert.Single(facts.Orphans));
    }

    /// <summary>The facts of the first message of the conversation, both its names decided to pseudonymize, under the map given.</summary>
    private static MessageFacts FactsOf(params MessageEntry[] map) => MessageFacts.Of(new MessageText(1, 0, Raw, [Person(3, 9), Person(12, 19)], map), Answer, (Steps, Swap));
}
