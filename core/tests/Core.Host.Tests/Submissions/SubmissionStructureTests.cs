using Core.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// Every new item of a conversation and of a comment leaves the ingestion with its structure (issue 126): the database keeps the columns open for the items written before them, so the
/// ingestion is what obliges it. The author of a message goes as the marker its map holds for the author, never the name.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionStructureTests
{
    private const string Answered =
        /*lang=json*/ """{"formato":"cdg-conversa/1","mensagens":[{"id":"a","remetente":"ZQXUM","instante":"2031-03-04T08:00:00Z","texto":"ZQXPRIMEIRO"},""" +
        /*lang=json*/ """{"id":"b","remetente":"ZQXDOIS","instante":"2031-03-04T08:01:00Z","responde_a":"a","texto":"ZQXSEGUNDO"}]}""";

    // The answer comes first in the file and the message it answers after it: the instant, not the line, says which is first.
    private const string OutOfOrder =
        /*lang=json*/ """{"formato":"cdg-conversa/1","mensagens":[{"id":"b","remetente":"ZQXDOIS","instante":"2031-03-04T08:01:00Z","responde_a":"a","texto":"ZQXSEGUNDO"},""" +
        /*lang=json*/ """{"id":"a","remetente":"ZQXUM","instante":"2031-03-04T08:00:00Z","texto":"ZQXPRIMEIRO"}]}""";

    private const string Structures =
        "SELECT concat_ws('|', i.position, coalesce(i.replies_to::text, '-'), to_char(i.said_at AT TIME ZONE 'UTC', 'HH24:MI'), coalesce(i.author_marker, '-'), "
        + "coalesce((SELECT bool_or(m.author) FROM content.item_marker m WHERE m.item_id = i.id AND m.marker = i.author_marker)::text, '-')) "
        + "FROM content.item_text i ORDER BY i.position";

    [DatabaseFact]
    public async Task EveryMessageLeavesWithItsPositionAnswerInstantAndTheMarkerOfItsAuthor()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var (outcome, _) = await world.SubmitUntilKeptAsync(Answered);
        var stored = await world.StoredAsync(Structures);

        Assert.NotNull(outcome.Batch);
        Assert.Collection(
            stored,
            first => Assert.Matches(@"^0\|-\|08:00\|PESSOA_\d{8}\|true$", first),
            second => Assert.Matches(@"^1\|0\|08:01\|PESSOA_\d{8}\|true$", second));
        Assert.DoesNotContain(stored, row => row.Contains("ZQX", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ConversationAppearsByInstantNotByFileOrder()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var (outcome, _) = await world.SubmitUntilKeptAsync(OutOfOrder);

        Assert.NotNull(outcome.Batch);
        Assert.Collection(
            await world.StoredAsync(Structures),
            first => Assert.Matches(@"^0\|-\|08:00\|PESSOA_\d{8}\|true$", first),
            second => Assert.Matches(@"^1\|0\|08:01\|PESSOA_\d{8}\|true$", second));
    }

    [DatabaseFact]
    public async Task CommentLeavesWithItsPositionAndInstantAndNoAuthorInTheClear()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var comment = SubmissionWorld.Messages(("ZQXUM", "ZQXSOZINHO"));

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(comment) with { DeclaredForm = MaterialForm.Comment });

        Assert.NotNull(outcome.Batch);
        Assert.Equal(["0|-|08:00|-|-"], await world.StoredAsync(Structures));
    }
}
