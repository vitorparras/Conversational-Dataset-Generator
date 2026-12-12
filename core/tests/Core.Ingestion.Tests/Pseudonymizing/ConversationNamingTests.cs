using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The markers of the names new to a message of a conversation rerun (issue 958, decision 0060), with no database: a name the maps of the other messages pair takes their marker
/// without the service; a name left with none is refused when a message of the conversation was emptied, and otherwise takes the marker of the message the service groups it with.
/// A map that does not open leaves the name unanswered; the message rerun is taken as given, never opened by the reading.
/// </summary>
public sealed class ConversationNamingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MissingArgumentsAreRefusedByTheirNames()
    {
        var naming = new ConversationNaming();
        var work = new NamingConversation().Work(Items);

        var withoutWork = await Assert.ThrowsAsync<ArgumentNullException>(() => naming.NamesAsync(null!, Own, [ZqxAninha], Token));
        var withoutOwn = await Assert.ThrowsAsync<ArgumentNullException>(() => naming.NamesAsync(work, null!, [ZqxAninha], Token));
        var withoutFresh = await Assert.ThrowsAsync<ArgumentNullException>(() => naming.NamesAsync(work, Own, null!, Token));

        Assert.Equal(("work", "own", "fresh"), (withoutWork.ParamName, withoutOwn.ParamName, withoutFresh.ParamName));
    }

    [Fact]
    public async Task NamesTheMapsPairTakeTheirMarkersWithoutTheService()
    {
        var conversation = new NamingConversation();
        conversation.Maps[11] = [new MessageEntry("PESSOA_8", MarkerKind.Person, "ZqxAninha", false)];

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal((false, "PESSOA_8", 0, 0), (outcome.Refused, outcome.Names!.Shared[ZqxAninha], outcome.Names.NewGroups.Count, conversation.Asked.Count));
    }

    [Fact]
    public async Task NameWithNoPairInAConversationThatLostAMessageIsRefusedWithoutTheService()
    {
        var conversation = new NamingConversation();
        ConversationItem[] items = [new(1, true, null), new(2, false, 12)];

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(items), Own, [ZqxAninha], Token);

        Assert.Equal((NamingOutcome.Refusal, 0), (outcome, conversation.Asked.Count));
    }

    [Fact]
    public async Task MapThatDoesNotOpenLeavesTheNameNeitherNamedNorRefused()
    {
        var conversation = new NamingConversation();
        conversation.Maps[11] = null;

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(new NamingOutcome(null, false), outcome);
    }

    [Fact]
    public async Task NameWithNoPairTakesTheMarkerOfTheOtherMessageTheServiceGroupsItWith()
    {
        var conversation = new NamingConversation();

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal((false, ZqxAnaMarker, 0), (outcome.Refused, outcome.Names!.Shared[ZqxAninha], outcome.Names.NewGroups.Count));
    }

    [Fact]
    public async Task ServiceIsAskedForTheTextsOfTheConversationInOrderEachWithItsAuthor()
    {
        var conversation = new NamingConversation();

        _ = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal([new ItemText(FirstRaw, null), new ItemText(OwnRaw, "ZqxBeto")], Assert.Single(conversation.Asked));
    }

    [Fact]
    public async Task MessageRerunIsTakenAsGivenAndNeverOpenedByTheReading()
    {
        var conversation = new NamingConversation();

        _ = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal([11L], conversation.MapsOpened);
        Assert.Equal([1L], conversation.RawsRead);
    }
}
