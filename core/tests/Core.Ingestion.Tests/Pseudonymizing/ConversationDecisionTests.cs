using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The decision of the marker of a name new to a message rerun (issue 958, decision 0060), with no database: a person with no marker in its group is refused when an author of the
/// conversation has the same name regardless of case and accents, even out of its group, or when a message was never read or has in its map a name of its kind it does not show,
/// and takes a new marker for its group otherwise.
/// </summary>
public sealed class ConversationDecisionTests
{
    private const string Raw = "zqxcorta e ZqxJoao saiu";

    private static readonly OriginalOfKind ZqxJoao = new("ZqxJoao", MarkerKind.Person);

    private static readonly PseudonymSwap Swap = new(new TextBoundaries(), (inUseElsewhere, known) => new ConversationMarkers(Draws.Of(), inUseElsewhere, known));

    private static readonly MessageText Own = new(
        2, 1, Raw, [new DecidedOccurrence(new Occurrence(11, 18, OccurrenceKinds.Person, "", ""), Destination.Pseudonymize)], [new MessageEntry("PESSOA_2", MarkerKind.Person, "ZQXBETO", true)]);

    [Fact]
    public void PersonNamedAsAnAuthorOutOfItsGroupIsRefused()
    {
        var names = Decided("ZqxJoão", 7);

        Assert.Null(names);
    }

    [Fact]
    public void PersonNamedAsNoAuthorTakesANewMarkerForItsGroup()
    {
        var names = Decided("ZqxMaria", 7);

        Assert.Equal((0, 1), (names!.Shared.Count, names.NewGroups[ZqxJoao]));
    }

    [Fact]
    public void NameBesideAMessageNeverReadIsRefused()
    {
        var names = DecidedBeside(new MessageFacts(1, [], new HashSet<MarkerKind>(), true));

        Assert.Null(names);
    }

    [Fact]
    public void PersonBesideAMessageWhoseMapHoldsAPersonItDoesNotShowIsRefused()
    {
        var names = DecidedBeside(new MessageFacts(1, [], new HashSet<MarkerKind> { MarkerKind.Person }, false));

        Assert.Null(names);
    }

    [Fact]
    public void PersonBesideAMessageWhoseMapHoldsOnlyAPlaceItDoesNotShowTakesANewMarker()
    {
        var names = DecidedBeside(new MessageFacts(1, [], new HashSet<MarkerKind> { MarkerKind.Place }, false));

        Assert.Equal((0, 1), (names!.Shared.Count, names.NewGroups[ZqxJoao]));
    }

    /// <summary>The decision for the name of the second message, in group 1, the author of the first having the name and the group given.</summary>
    private static ConversationNames? Decided(string author, int group)
    {
        var answer = new ItemAnalysisResponse(
            [new GroupedOccurrence(1, 11, 18, OccurrenceKinds.Person, "PROPN", "nsubj", 1)], [new AuthorGroup(author, group), new AuthorGroup("ZQXBETO", 8)], ModelVersion: null);
        MessageFacts[] all =
        [
            new(1, [], new HashSet<MarkerKind>(), false) { Author = new AuthorFacts(group, "PESSOA_1", MessageFacts.NameDigest(author, new TextBoundaries())) },
            new(2, [], new HashSet<MarkerKind>(), false) { Author = new AuthorFacts(8, "PESSOA_2", MessageFacts.NameDigest("ZQXBETO", new TextBoundaries())) },
        ];
        return ConversationDecision.Decided(Own, all, answer, NamingConversation.Steps, Swap, [ZqxJoao], new Dictionary<OriginalOfKind, string>());
    }

    /// <summary>The decision for the name of the second message, in group 1, with no author nor marker in the conversation, beside the facts of the first message given.</summary>
    private static ConversationNames? DecidedBeside(MessageFacts first)
    {
        var answer = new ItemAnalysisResponse([new GroupedOccurrence(1, 11, 18, OccurrenceKinds.Person, "PROPN", "nsubj", 1)], [], ModelVersion: null);
        MessageFacts[] all = [first, new(2, [], new HashSet<MarkerKind>(), false)];
        return ConversationDecision.Decided(Own, all, answer, NamingConversation.Steps, Swap, [ZqxJoao], new Dictionary<OriginalOfKind, string>());
    }
}
