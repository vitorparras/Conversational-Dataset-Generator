using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using static Core.Ingestion.Tests.Pseudonymizing.NamingConversation;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// What the naming keeps of a conversation between the reruns of its messages (issue 958): the answer of the service, asked once and taken again by the next rerun, and the other
/// messages it read, read again only when their map changed. A service that did not answer leaves the name unanswered and is asked again the next time. A conversation of other
/// messages is asked on its own; sixteen conversations are kept, and the seventeenth lets the kept ones go. The names grouped by the service carry the model of the answer they came
/// from, the kept one included, and the contract; names the maps pair carry none, as no analysis was asked.
/// </summary>
public sealed class ConversationNamingAnswerTests
{
    private const int Remembered = 16;

    private const int FirstOther = 100;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SecondRerunOfTheConversationTakesTheAnswerKeptAndReadsNoMessageAgain()
    {
        var conversation = new NamingConversation();
        var naming = new ConversationNaming();

        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        var second = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal((ZqxAnaMarker, 1, 1), (second.Names!.Shared[ZqxAninha], conversation.Asked.Count, conversation.RawsRead.Count));
    }

    [Fact]
    public async Task ServiceThatDidNotAnswerLeavesTheNameUnansweredAndIsAskedAgainNextTime()
    {
        var conversation = new NamingConversation { Answer = null };
        var naming = new ConversationNaming();

        var unanswered = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        conversation.Answer = Grouped;
        var answered = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal((NamingOutcome.Unanswered, ZqxAnaMarker, 2), (unanswered, answered.Names!.Shared[ZqxAninha], conversation.Asked.Count));
    }

    [Fact]
    public async Task MessageWhoseMapChangedIsReadAgainUnderTheAnswerKept()
    {
        var conversation = new NamingConversation();
        conversation.Maps[13] = [AnaEntry];
        var naming = new ConversationNaming();
        ConversationItem[] changed = [new(1, false, 13), new(2, false, 12)];

        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        var again = await naming.NamesAsync(conversation.Work(changed), Own, [ZqxAninha], Token);

        Assert.Equal((ZqxAnaMarker, 2, 1), (again.Names!.Shared[ZqxAninha], conversation.RawsRead.Count, conversation.Asked.Count));
    }

    [Fact]
    public async Task ConversationOfOtherMessagesIsAskedOnItsOwn()
    {
        var conversation = new NamingConversation();
        var naming = new ConversationNaming();
        ConversationItem[] other = [new(3, false, 11), new(2, false, 12)];

        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        _ = await naming.NamesAsync(conversation.Work(other), Own, [ZqxAninha], Token);

        Assert.Equal(2, conversation.Asked.Count);
    }

    [Fact]
    public async Task ConversationIsKeptWhileSixteenAreKept()
    {
        var conversation = new NamingConversation();
        var naming = new ConversationNaming();

        await NamedInTheFirstAndInOthersAsync(naming, conversation, Remembered - 1);
        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(Remembered, conversation.Asked.Count);
    }

    [Fact]
    public async Task SeventeenthConversationLetsTheKeptOnesGoSoTheFirstIsAskedAgain()
    {
        var conversation = new NamingConversation();
        var naming = new ConversationNaming();

        await NamedInTheFirstAndInOthersAsync(naming, conversation, Remembered);
        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(Remembered + 2, conversation.Asked.Count);
    }

    /// <summary>Names in the conversation of items 1 and 2, then in as many others, each of one other item, with its own map, and the message rerun.</summary>
    private static async Task NamedInTheFirstAndInOthersAsync(ConversationNaming naming, NamingConversation conversation, int others)
    {
        _ = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        foreach (var other in Enumerable.Range(FirstOther, others))
        {
            _ = await naming.NamesAsync(conversation.Work([new(other, false, other), new(2, false, 12)]), Own, [ZqxAninha], Token);
        }
    }

    [Fact]
    public async Task NamesGroupedByTheServiceCarryTheModelOfTheAnswerKeptAndTheContract()
    {
        var conversation = new NamingConversation { Answer = Grouped with { ModelVersion = "zqx-model@8" } };
        var naming = new ConversationNaming();

        var first = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);
        conversation.Answer = Grouped with { ModelVersion = "zqx-model@9" };
        var second = await naming.NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(("zqx-model@8", ContractVersion.Current), (first.ModelVersion, first.ContractVersion));
        Assert.Equal(("zqx-model@8", ContractVersion.Current, 1), (second.ModelVersion, second.ContractVersion, conversation.Asked.Count));
    }

    [Fact]
    public async Task ModelLongerThanTheColumnHoldsIsNotCarriedButTheContractIs()
    {
        var conversation = new NamingConversation { Answer = Grouped with { ModelVersion = "z@" + new string('1', 127) } };

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(((string?)null, ContractVersion.Current), (outcome.ModelVersion, outcome.ContractVersion));
    }

    [Fact]
    public async Task NamesTheMapsPairCarryNoVersionAsNoAnalysisWasAsked()
    {
        var conversation = new NamingConversation { Answer = Grouped with { ModelVersion = "zqx-model@8" } };
        conversation.Maps[11] = [new MessageEntry("PESSOA_8", MarkerKind.Person, "ZqxAninha", false)];

        var outcome = await new ConversationNaming().NamesAsync(conversation.Work(Items), Own, [ZqxAninha], Token);

        Assert.Equal(((string?)null, (string?)null, 0), (outcome.ModelVersion, outcome.ContractVersion, conversation.Asked.Count));
    }
}
