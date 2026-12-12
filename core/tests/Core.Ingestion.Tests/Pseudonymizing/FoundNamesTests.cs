using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The names new to a message and the markers the maps gave them (issue 958): a search starts with every name and no pair; a map pairs the names whose digest it holds, and a name
/// already paired keeps the marker of the first map. The maps opened for a search are kept for it, so one is opened once; a map that did not open is not kept.
/// </summary>
public sealed class FoundNamesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SearchStartsWithEveryNameAndNoPair()
    {
        var found = new FoundNames([ZqxAna, ZqxAninha]);

        Assert.Equal((2, 0, false), (found.Fresh.Count, found.Shared.Count, found.Complete));
    }

    [Fact]
    public void MapPairsOnlyTheNamesWhoseDigestItHolds()
    {
        var found = new FoundNames([ZqxAna, ZqxAninha]);

        found.Pair(new Dictionary<string, string> { [ConversationMaps.Digest(ZqxAna)] = ZqxAnaMarker });

        Assert.Equal((1, ZqxAnaMarker, false), (found.Shared.Count, found.Shared[ZqxAna], found.Complete));
    }

    [Fact]
    public void NamePairedKeepsTheMarkerOfTheFirstMap()
    {
        var found = new FoundNames([ZqxAna, ZqxAninha]);

        found.Pair(new Dictionary<string, string> { [ConversationMaps.Digest(ZqxAna)] = ZqxAnaMarker });
        found.Pair(new Dictionary<string, string> { [ConversationMaps.Digest(ZqxAna)] = "PESSOA_9", [ConversationMaps.Digest(ZqxAninha)] = "PESSOA_8" });

        Assert.Equal((ZqxAnaMarker, "PESSOA_8", true), (found.Shared[ZqxAna], found.Shared[ZqxAninha], found.Complete));
    }

    [Fact]
    public async Task MapOpenedIsKeptForTheSearch()
    {
        var conversation = new NamingConversation();
        var found = new FoundNames([ZqxAninha]);

        _ = await found.EntriesAsync(conversation.Reading(Items), 11, Token);
        var again = await found.EntriesAsync(conversation.Reading(Items), 11, Token);

        Assert.Equal([AnaEntry], again!);
        Assert.Equal([11L], conversation.MapsOpened);
    }

    [Fact]
    public async Task MapThatDidNotOpenIsOpenedAgain()
    {
        var conversation = new NamingConversation();
        conversation.Maps[11] = null;
        var found = new FoundNames([ZqxAninha]);

        _ = await found.EntriesAsync(conversation.Reading(Items), 11, Token);
        _ = await found.EntriesAsync(conversation.Reading(Items), 11, Token);

        Assert.Equal([11L, 11L], conversation.MapsOpened);
    }

    [Fact]
    public async Task ItemWithNoMapHasNoEntriesAndOpensNothing()
    {
        var conversation = new NamingConversation();

        var entries = await new FoundNames([ZqxAninha]).EntriesAsync(conversation.Reading(Items), null, Token);

        Assert.Equal((0, 0), (entries!.Count, conversation.MapsOpened.Count));
    }
}
