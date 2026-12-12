using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// Where a name new to a message rerun takes its marker from (issue 958, decision 0060): first from a message that holds one for the same name as the steps in force write it,
/// then from a mention of its group and kind in the message itself, then, for a person,
/// from an author of the conversation in its group, and last from the earliest mention of its group and kind in the first other message that has one.
/// </summary>
public sealed class ConversationDecisionMarkerTests
{
    private const string OwnMarker = "PESSOA_9";

    private const string AuthorMarker = "PESSOA_1";

    private const string OtherMarker = "PESSOA_5";

    private const int Group = 1;

    private static readonly OriginalOfKind ZqxJoao = new("ZqxJoao", MarkerKind.Person);

    private static readonly OriginalOfKind Lapa = new("ZqxLapa", MarkerKind.Place);

    private static readonly PseudonymSwap Swap = new(new TextBoundaries(), (inUseElsewhere, known) => new ConversationMarkers(Draws.Of(), inUseElsewhere, known));

    private static readonly MessageText OwnPerson = new(2, 1, "zqxcorta e ZqxJoao saiu", [Decided(11, 18, OccurrenceKinds.Person)], []);

    private static readonly MessageText OwnPlace = new(2, 1, "zqxfoi a ZqxLapa", [Decided(9, 16, OccurrenceKinds.Location)], []);

    private static readonly ItemAnalysisResponse Answer = new(
        [new GroupedOccurrence(1, 11, 18, OccurrenceKinds.Person, "PROPN", "nsubj", Group), new GroupedOccurrence(1, 9, 16, OccurrenceKinds.Location, "PROPN", "obl", Group)],
        [],
        ModelVersion: null);

    private static readonly AuthorFacts AuthorInGroup = new(Group, AuthorMarker, "ZQXCAIO");

    [Fact]
    public void PersonTakesTheMarkerAMessageHoldsForTheSameNameBeforeTheOneOfItsGroup()
    {
        var other = Facts(1, null) with { Produced = [(ConversationMaps.Digest(Lapa), "LUGAR_4"), (ConversationMaps.Digest(ZqxJoao), OtherMarker)] };

        var marker = PersonMarker(other, Facts(2, null, Person(Group, 11, OwnMarker)));

        Assert.Equal(OtherMarker, marker);
    }

    [Fact]
    public void PersonTakesTheMarkerOfItsGroupInItsOwnMessageFirst()
    {
        var marker = PersonMarker(Facts(1, AuthorInGroup, Person(Group, 0, OtherMarker)), Facts(2, null, Person(Group, 11, OwnMarker)));

        Assert.Equal(OwnMarker, marker);
    }

    [Fact]
    public void PersonWithNoMarkerInItsMessageTakesTheMarkerOfAnAuthorInItsGroup()
    {
        var marker = PersonMarker(Facts(1, AuthorInGroup, Person(Group, 0, OtherMarker)), Facts(2, null));

        Assert.Equal(AuthorMarker, marker);
    }

    [Fact]
    public void PlaceInTheGroupOfThePersonDoesNotGiveItsMarker()
    {
        var marker = PersonMarker(Facts(1, null, Person(Group, 0, OtherMarker)), Facts(2, null, new NamedMention(Group, 11, "LUGAR_3", MarkerKind.Place)));

        Assert.Equal(OtherMarker, marker);
    }

    [Fact]
    public void PersonOfAnotherGroupDoesNotGiveItsMarker()
    {
        var marker = PersonMarker(Facts(1, null, Person(Group, 0, OtherMarker)), Facts(2, null, Person(Group + 1, 11, OwnMarker)));

        Assert.Equal(OtherMarker, marker);
    }

    [Fact]
    public void PersonWithNoAuthorInItsGroupTakesTheEarliestMarkerOfTheFirstOtherMessage()
    {
        var marker = PersonMarker(Facts(1, null, Person(Group, 20, "PESSOA_6"), Person(Group, 4, OtherMarker)), Facts(2, null), Facts(3, null, Person(Group, 0, "PESSOA_0")));

        Assert.Equal(OtherMarker, marker);
    }

    [Fact]
    public void PlaceTakesTheMarkerOfItsGroupInAnotherMessageAndNeverTheAuthors()
    {
        var shared = ConversationDecision.Decided(
            OwnPlace,
            [Facts(1, AuthorInGroup, new NamedMention(Group, 0, "LUGAR_4", MarkerKind.Place)), Facts(2, null)],
            Answer,
            NamingConversation.Steps,
            Swap,
            [Lapa],
            new Dictionary<OriginalOfKind, string>());

        Assert.Equal("LUGAR_4", shared!.Shared[Lapa]);
    }

    /// <summary>The marker ZqxJoao, the person of the second message in group 1, takes beside the facts given; none when it takes a new one.</summary>
    private static string? PersonMarker(params MessageFacts[] all) =>
        ConversationDecision.Decided(OwnPerson, all, Answer, NamingConversation.Steps, Swap, [ZqxJoao], new Dictionary<OriginalOfKind, string>())!.Shared.GetValueOrDefault(ZqxJoao);

    private static MessageFacts Facts(long itemId, AuthorFacts? author, params NamedMention[] named) =>
        new(itemId, named, new HashSet<MarkerKind>(), false) { Author = author };

    private static NamedMention Person(int group, int start, string marker) => new(group, start, marker, MarkerKind.Person);

    private static DecidedOccurrence Decided(int start, int end, string kind) => new(new Occurrence(start, end, kind, "", ""), Destination.Pseudonymize);
}
