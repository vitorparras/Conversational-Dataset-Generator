using Core.Host.Submissions;
using Core.Ingestion;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// Every new item of a conversation and of a comment leaves the ingestion with its structure (issue 126): the database keeps the columns open for the items written before them, so the
/// ingestion is what obliges it. The author of a message and of a comment goes as the marker its map holds for the author, never the name.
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
    public async Task CommentLeavesWithItsInstantAndTheMarkerOfItsAuthor()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var comment = SubmissionWorld.Messages(("ZQXUM", "ZQXSOZINHO"));

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(comment) with { DeclaredForm = MaterialForm.Comment });

        var stored = await world.StoredAsync(Structures);

        Assert.NotNull(outcome.Batch);
        Assert.Matches(@"^0\|-\|08:00\|PESSOA_\d{8}\|true$", Assert.Single(stored));
        Assert.DoesNotContain(stored, row => row.Contains("ZQX", StringComparison.Ordinal));
    }

    // The only reader there is reads no document, so the storing step proves it, with a material the conference would accept as one.
    [DatabaseFact]
    public async Task DocumentLeavesWithThePositionOfEachSectionAndNothingElse()
    {
        await using var world = await SubmissionWorld.CreateAsync();
        var conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);
        var batches = new IngestionBatches(world.DataSource, conditions);
        var opened = await batches.OpenAsync(new BatchOpening(SubmissionWorld.Domain, SubmissionWorld.Person), TestContext.Current.CancellationToken);
        var instant = new DateTimeOffset(2031, 3, 4, 8, 0, 0, TimeSpan.Zero);
        var material = new ReadMaterial([new ReadUnit("ZQXTERCEIRO", null, instant, null, []), new ReadUnit("ZQXQUARTO", null, instant, null, [])]);
        var document = SubmissionWorld.AcceptedAs(MaterialForm.Document, material);
        var kept = new SubmissionStoring.Kept(SubmissionWorld.Domain, opened.BatchId!.Value, material, MaterialForm.Document, document, SubmissionWorld.Person);

        var intake = SubmissionWorld.Intake(1_000_000, conditions, world.Content, world.DataSource);
        var stored = await new SubmissionStoring.Keeper(batches, intake, NullLogger.Instance).KeepAsync(kept, TestContext.Current.CancellationToken);

        Assert.Equal(SubmissionStoring.Keeping.Kept, stored);
        Assert.Equal(["0|-|-|-", "1|-|-|-"], await world.StoredAsync(Structures));
    }
}
