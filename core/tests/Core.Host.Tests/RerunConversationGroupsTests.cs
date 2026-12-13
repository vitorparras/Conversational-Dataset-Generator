using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;
using Word = Core.Host.Tests.Submissions.GroupTableRecognizer.Word;

namespace Core.Host.Tests;

/// <summary>
/// The names a rerun of a conversation brings back with no pair in any map of it (issue 958): the service groups the texts of the conversation again, as at the submission (decision
/// 0060), and a name of a group gets the marker the group holds of the same kind, or one new marker for the group, and is refused when a map of the conversation may hold the person
/// under another spelling.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunConversationGroupsTests
{
    private static readonly (string, string)[] ZqxJoao = [("ZqxJoão", "PERSON"), ("ZqxJoao", "PERSON")];

    // Condition 3: the two spellings of one person, each freed in its own message, get one marker, whichever message reruns first.
    [DatabaseTheory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task TwoSpellingsOfOnePersonGetOneMarkerInEitherOrder(int first, int second)
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoao", 1)), [("ZQXANA", $"{Cut} ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var holds = await rerun.HoldAllAsync();

        RerunResult[] results = [await rerun.ResanitizeAsync(holds[first]), await rerun.ResanitizeAsync(holds[second])];

        var after = await rerun.TextsAsync();
        Assert.All(results, result => Assert.Equal(RerunOutcome.Replaced, result.Outcome));
        Assert.Equal(MarkerOf(after[0]), MarkerOf(after[1]));
    }

    // Condition 1 of the review of the L2-i: two spellings of a new person in the same message, of one group and one kind, get one new marker.
    [DatabaseFact]
    public async Task TwoSpellingsOfANewPersonInOneMessageGetOneMarker()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoao", 1)), [("ZQXANA", "oi"), ("ZQXBETO", $"{Cut} ZqxJoão e ZqxJoao saíram")], ZqxJoao);
        var holds = await rerun.HoldAllAsync();

        var result = await rerun.ResanitizeAsync(holds[1]);

        var markers = MarkersOf((await rerun.TextsAsync())[1]);
        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
        Assert.Equal([markers[0], markers[0]], markers);
    }

    // Item f2: a person no other message names gets a new marker, and the other message keeps its text.
    [DatabaseFact]
    public async Task PersonNoOtherMessageNamesGetsANewMarker()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxCarla", 2), PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxCarla chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")], ZqxJoao);
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());

        var result = await rerun.ResanitizeAsync(holds[1]);

        var after = await rerun.TextsAsync();
        Assert.Equal((RerunOutcome.Replaced, before[0]), (result.Outcome, after[0]));
        Assert.StartsWith("PESSOA_", MarkerOf(after[1]), StringComparison.Ordinal);
        Assert.NotEqual(MarkerOf(after[0]), MarkerOf(after[1]));
    }

    // Condition 1: the author of a message, named in another with another spelling in the group of the author, gets the marker of the author.
    [DatabaseFact]
    public async Task AuthorNamedWithAnotherSpellingGetsTheMarkerOfTheAuthor()
    {
        var table = Table(PersonOf("ZqxJoao", 1));
        table.Authors["ZqxJoão"] = 1;
        await using var rerun = await CreateAsync(table, [("ZqxJoão", "oi"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var (items, holds) = (await rerun.ItemsAsync(), await rerun.HoldAllAsync());

        var result = await rerun.ResanitizeAsync(holds[1]);

        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
        Assert.Equal(await rerun.AuthorMarkerAsync(items[0]), MarkerOf((await rerun.TextsAsync())[1]));
    }

    // Condition 1, the guard: the name of an author, but out of the group of the author, is refused rather than given a second marker.
    [DatabaseFact]
    public async Task NameOfAnAuthorOutOfItsGroupIsRefused()
    {
        var table = Table(PersonOf("ZqxJoao", 1));
        table.Authors["ZqxJoão"] = 7;
        await using var rerun = await CreateAsync(table, [("ZqxJoão", "oi"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var (before, holds, items) = (await rerun.TextsAsync(), await rerun.HoldAllAsync(), await rerun.ItemsAsync());
        Assert.Matches("^PESSOA_[0-9]+$", await rerun.AuthorMarkerAsync(items[0]));
        rerun.Recognizer.Forget();

        var result = await rerun.ResanitizeAsync(holds[1]);

        Assert.Equal(1, rerun.Recognizer.Calls);
        Assert.Equal((RerunOutcome.Refused, RerunRefusal.PseudonymWithoutPair), (result.Outcome, result.Refusal));
        Assert.Equal(before, await rerun.TextsAsync());
    }

    // Condition 4: a map of the conversation holding a person the steps in force no longer give may hold the new one under another spelling, and the new one is refused.
    [DatabaseFact]
    public async Task OrphanOfTheSameKindRefusesTheNewPerson()
    {
        var steps = InForceForgetting(("ZqxCarla", "PERSON"));
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxCarla", 2), PersonOf("ZqxJoao", 1)), [("ZQXANA", "ZqxCarla chegou"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync(steps));

        var result = await rerun.ResanitizeAsync(holds[1], steps);

        Assert.Equal((RerunOutcome.Refused, RerunRefusal.PseudonymWithoutPair), (result.Outcome, result.Refusal));
        Assert.Equal(before, await rerun.TextsAsync());
    }

    // Condition 4: an orphan of another kind does not stand for a person, and the new person gets its marker.
    [DatabaseFact]
    public async Task OrphanOfAnotherKindDoesNotRefuseTheNewPerson()
    {
        var steps = InForceForgetting(("ZqxRecife", "LOCATION"));
        await using var rerun = await CreateAsync(Table(new Word("ZqxRecife", "LOCATION", 2), PersonOf("ZqxJoao", 1)), [("ZQXANA", "ZqxRecife chegou"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var holds = await rerun.HoldAllAsync(steps);

        var result = await rerun.ResanitizeAsync(holds[1], steps);

        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
        Assert.StartsWith("PESSOA_", MarkerOf((await rerun.TextsAsync())[1]), StringComparison.Ordinal);
    }

    // Item f3: the service down gives no new marker; the try is spent and every map stays as it was.
    [DatabaseFact]
    public async Task ServiceDownLeavesEveryMapAsItWas()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoao", 1)), [("ZQXANA", "oi"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var (maps, holds) = (await rerun.StoredMapsAsync(), await rerun.HoldAllAsync());
        rerun.Recognizer.Down = true;

        var result = await rerun.ResanitizeAsync(holds[1]);

        Assert.Equal(RerunOutcome.Failed, result.Outcome);
        Assert.Equal(maps, await rerun.StoredMapsAsync());
    }

    // Item f3: the service down spends every try of the message, which ends refused as failed, with every map as it was.
    [DatabaseFact]
    public async Task ServiceDownSpendsEveryTryOfTheMessage()
    {
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoao", 1)), [("ZQXANA", "oi"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu")], ZqxJoao);
        var maps = await rerun.StoredMapsAsync();
        rerun.Recognizer.Down = true;

        var progress = await rerun.RerunAsync();

        Assert.Equal((0L, 1L, 1L), (progress.Queued + progress.Held, progress.Identical, progress.Refused));
        Assert.Equal(RerunRefusal.Failed, Assert.Single(progress.Refusals).Refusal);
        Assert.Equal(maps, await rerun.StoredMapsAsync());
    }

    // Item f4: a conversation that lost a message since the submission is not grouped again, which could join two people; the service is not asked.
    [DatabaseFact]
    public async Task ConversationThatLostAMessageIsRefusedWithoutAskingTheService()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoao", 1)), [("ZQXANA", $"{Cut} ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoao saiu"), ("ZQXCAIO", "ok")], ZqxJoao);
        await rerun.EmptyAsync((await rerun.ItemsAsync())[2]);
        var holds = await rerun.HoldAllAsync();
        rerun.Recognizer.Forget();

        var result = await rerun.ResanitizeAsync(holds[0]);

        Assert.Equal((RerunOutcome.Refused, RerunRefusal.PseudonymWithoutPair, 0), (result.Outcome, result.Refusal, rerun.Recognizer.Calls));
    }

    // Decision 0061: in a conversation that lost a message, a name new to the message with a pair in the map of another still takes the marker of the pair. Only a name left without a
    // pair is refused for the message lost, so the pair is looked for first: were the lost message judged before the maps, this message would be refused with the pair at hand.
    [DatabaseFact]
    public async Task ConversationThatLostAMessageStillGivesANameWithAPairTheMarkerOfThePair()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu"), ("ZQXCAIO", "ok")], ("ZqxJoão", "PERSON"));
        var before = await rerun.TextsAsync();
        await rerun.EmptyAsync((await rerun.ItemsAsync())[2]);
        var holds = await rerun.HoldAllAsync();
        rerun.Recognizer.Forget();

        var result = await rerun.ResanitizeAsync(holds[1]);

        var after = await SealedColumns.OpenedAsync(rerun.World.Submissions, ContentColumns.PseudonymizedText, "item_text", "WHERE emptied_at IS NULL");
        Assert.Equal((RerunOutcome.Replaced, 0), (result.Outcome, rerun.Recognizer.Calls));
        Assert.Equal(MarkerOf(before[0]), MarkerOf(after[1]));
    }

    // Item f5: of two markers of the group, the one of the message that came in first; the other stays where it was.
    [DatabaseFact]
    public async Task GroupOfTwoMarkersGivesTheOneOfTheFirstMessage()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoana", 2), PersonOf("ZqxJoao", 3)),
            [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", "ZqxJoana saiu"), ("ZQXCAIO", $"{Cut} e ZqxJoao voltou")],
            ("ZqxJoao", "PERSON"));
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());
        rerun.Recognizer.Regroup("ZqxJoana", 1);
        rerun.Recognizer.Regroup("ZqxJoao", 1);

        var result = await rerun.ResanitizeAsync(holds[2]);

        var after = await rerun.TextsAsync();
        Assert.Equal((RerunOutcome.Replaced, before[1]), (result.Outcome, after[1]));
        Assert.Equal(MarkerOf(before[0]), MarkerOf(after[2]));
    }

    // Item f5: the marker the message holds in the group comes before the one of a message that came in first.
    [DatabaseFact]
    public async Task GroupGivesTheMarkerTheMessageHolds()
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf("ZqxJoão", 1), PersonOf("ZqxJoana", 2), PersonOf("ZqxJoao", 3)),
            [("ZQXANA", "ZqxJoão chegou"), ("ZQXCAIO", $"{Cut} ZqxJoana e ZqxJoao voltaram")],
            ("ZqxJoao", "PERSON"));
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());
        rerun.Recognizer.Regroup("ZqxJoana", 1);
        rerun.Recognizer.Regroup("ZqxJoao", 1);

        var result = await rerun.ResanitizeAsync(holds[1]);

        var held = MarkerOf(before[1]);
        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
        Assert.Equal([held, held], MarkersOf((await rerun.TextsAsync())[1]));
    }

    // Item f6: a place of the same text and group as a person of another message is not that person.
    [DatabaseFact]
    public async Task PlaceDoesNotTakeTheMarkerOfAPersonOfTheSameText()
    {
        await using var rerun = await CreateAsync(
            Table(new Word("ZqxParis", "PERSON", 1, Text: 0), new Word("ZqxParis", "LOCATION", 1, Text: 1)),
            [("ZQXANA", "ZqxParis chegou"), ("ZQXBETO", $"{Cut} fui a ZqxParis")], ("ZqxParis", "LOCATION"));
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());

        var result = await rerun.ResanitizeAsync(holds[1]);

        var after = await rerun.TextsAsync();
        Assert.Equal((RerunOutcome.Replaced, before[0]), (result.Outcome, after[0]));
        Assert.StartsWith("LUGAR_", MarkerOf(after[1]), StringComparison.Ordinal);
    }

    // Item f6, in the map of the message: a place of the same text as a person the message holds gets a marker of a place, and the person keeps its own.
    [DatabaseFact]
    public async Task PlaceDoesNotTakeTheMarkerOfAPersonOfItsOwnMap()
    {
        await using var rerun = await CreateAsync(
            Table(new Word("ZqxParis", "PERSON", 1, Nth: 0), new Word("ZqxParis", "LOCATION", 2, Nth: 1)), [("ZQXANA", $"{Cut} ZqxParis foi a ZqxParis")], ("ZqxParis", "LOCATION"));
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());

        var result = await rerun.ResanitizeAsync(holds[0]);

        var markers = MarkersOf((await rerun.TextsAsync())[0]);
        Assert.Equal((RerunOutcome.Replaced, MarkerOf(before[0])), (result.Outcome, markers[0]));
        Assert.StartsWith("LUGAR_", markers[1], StringComparison.Ordinal);
    }

    // Item f6, across the maps: a place takes the marker of the place of its group, never the one of a person of the same text that came in first.
    [DatabaseFact]
    public async Task PlaceTakesTheMarkerOfThePlaceOfItsGroup()
    {
        await using var rerun = await CreateAsync(
            Table(new Word("ZqxParis", "PERSON", 2, Text: 0), new Word("ZqxParís", "LOCATION", 1, Text: 1), new Word("ZqxParis", "LOCATION", 1, Text: 2)),
            [("ZQXANA", "ZqxParis chegou"), ("ZQXBETO", "fui a ZqxParís"), ("ZQXCAIO", $"{Cut} voltei a ZqxParis")],
            ("ZqxParis", "LOCATION"));
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());

        var result = await rerun.ResanitizeAsync(holds[2]);

        var after = await rerun.TextsAsync();
        Assert.Equal((RerunOutcome.Replaced, before[0], before[1]), (result.Outcome, after[0], after[1]));
        Assert.Equal(MarkerOf(before[1]), MarkerOf(after[2]));
    }
}
