using System.Security.Cryptography;
using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The pairs the maps of the other messages of a conversation give to the names new to a message (issue 958): the maps open in the order the messages came in, the message's own
/// map never, until each name has a pair; a map that does not open gives none. What is kept of a map is the digest of each original and kind, so a map kept is not opened again
/// until more than 1024 are kept and they are let go.
/// </summary>
public sealed class ConversationMapsTests
{
    private const int Remembered = 1024;

    private static readonly IReadOnlyList<ConversationItem> ThreeItems = [new(1, false, 11), new(3, false, 13), new(2, false, 12)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void DigestIsTheSha256OfTheNumberOfTheKindAndTheOriginal()
    {
        var digest = ConversationMaps.Digest(new OriginalOfKind("ZqxLapa", MarkerKind.Place));

        Assert.Equal(Convert.ToHexString(SHA256.HashData("1:ZqxLapa"u8)), digest);
    }

    [Fact]
    public async Task SearchStopsAtTheFirstMapThatPairsEveryName()
    {
        var conversation = new NamingConversation();

        var found = await new ConversationMaps().FoundAsync(conversation.Reading(ThreeItems), 2, [ZqxAna], Token);

        Assert.Equal((ZqxAnaMarker, true), (found!.Shared[ZqxAna], found.Complete));
        Assert.Equal([11L], conversation.MapsOpened);
    }

    [Fact]
    public async Task NameNoMapPairsLeavesTheSearchIncompleteAfterEveryOtherMapInOrder()
    {
        var conversation = new NamingConversation();

        var found = await new ConversationMaps().FoundAsync(conversation.Reading(ThreeItems), 2, [ZqxAninha], Token);

        Assert.Equal((0, false), (found!.Shared.Count, found.Complete));
        Assert.Equal([11L, 13L], conversation.MapsOpened);
    }

    [Fact]
    public async Task MapThatDoesNotOpenGivesNoPairs()
    {
        var conversation = new NamingConversation();
        conversation.Maps[11] = null;

        var found = await new ConversationMaps().FoundAsync(conversation.Reading(Items), 2, [ZqxAninha], Token);

        Assert.Null(found);
    }

    [Fact]
    public async Task MapKeptIsNotOpenedAgainBySearchesThatFollow()
    {
        var conversation = new NamingConversation();
        var maps = new ConversationMaps();

        _ = await maps.FoundAsync(conversation.Reading(ThreeItems), 2, [ZqxAninha], Token);
        var again = await maps.FoundAsync(conversation.Reading(Items), 2, [ZqxAna], Token);

        Assert.Equal(ZqxAnaMarker, again!.Shared[ZqxAna]);
        Assert.Equal([11L, 13L], conversation.MapsOpened);
    }

    [Fact]
    public async Task MapPastTheThousandTwentyFourKeptLetsTheKeptOnesGo()
    {
        var conversation = new NamingConversation();
        var maps = new ConversationMaps();
        ConversationItem[] many = [.. Enumerable.Range(1, Remembered + 1).Select(map => new ConversationItem(map, false, map))];

        _ = await maps.FoundAsync(conversation.Reading(many), 0, [ZqxAninha], Token);
        _ = await maps.FoundAsync(conversation.Reading([new(1, false, 1)]), 0, [ZqxAninha], Token);

        Assert.Equal(2, conversation.MapsOpened.Count(map => map == 1));
    }
}
