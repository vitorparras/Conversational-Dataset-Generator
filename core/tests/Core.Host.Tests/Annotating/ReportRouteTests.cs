using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The report of personal data made on the screen of annotation behind the real gates: the sentences the server cuts and offers, the closed list of motives, what is recorded for each
/// sentence marked, and what is refused with the marks given back and nothing recorded.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ReportRouteTests
{
    private const string Recorded =
        "SELECT coalesce(string_agg(concat_ws('|', item_id, span_start, span_end, motive, state), ',' ORDER BY id), '') FROM content.personal_data_report";

    private const string Clearances = "SELECT string_agg(concat_ws(':', item_id, id), ',' ORDER BY id) FROM content.item_cleared";

    private const string ItemsRead =
        "SELECT coalesce(string_agg(item_id::text, ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    private static readonly string[] Texts = ["zqx parte 1. zqx fim 1.", "zqx inteiro"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReportTakesAClosedMotiveAndNoFreeText()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var before = await world.ReadDraftsAsync(Clearances);
        var asked = await AskedAsync(world, items[0]);

        var typed = await SendAsync(world, items[0], asked, "zqx-texto-livre", $"{items[0]}:2");
        var afterTyped = await world.ReadDraftsAsync(Recorded);
        var sent = await SendAsync(world, items[0], typed, "lugar", $"{items[0]}:2");

        var form = FormOf(asked);
        Assert.Equal(["nome", "lugar", "contexto", "contato", "credencial", "outro"], Motives().Matches(form).Select(found => found.Groups[1].Value));
        Assert.DoesNotMatch("<textarea|type=\"text\"|type=\"search\"", form);
        Assert.Equal((HttpStatusCode.BadRequest, ""), (typed.Status, afterTyped));
        Assert.Contains(ReportRegion.MotiveMissing, typed.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{items[0]}:2\" checked", typed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-texto-livre", typed.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal($"{items[0]}|13|23|place|open", await world.ReadDraftsAsync(Recorded));
        Assert.Equal(before, await world.ReadDraftsAsync(Clearances));
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains("zqx fim 1", StringComparison.Ordinal) || line.Contains("zqx-texto-livre", StringComparison.Ordinal));
    }

    // The whole text of an item of a single sentence is the sentence, so it is offered; where there are sentences, only they are.
    [DatabaseFact]
    public async Task EverySentenceOfTheBlockIsOfferedAndEachOneMarkedIsAReport()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var asked = await AskedAsync(world, items[0]);
        string[] offered = [$"{items[0]}:1", $"{items[0]}:2", $"{items[1]}:0"];

        var sent = await SendAsync(world, items[0], asked, "nome", offered[0], offered[2]);
        var back = await world.ScreenAsync(items[0], mark: (sent.Location ?? "").Split('?')[^1], leaving: Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (asked.Status, sent.Status));
        Assert.Equal(offered, Pieces().Matches(FormOf(asked)).Select(found => found.Groups[1].Value));
        Assert.Equal($"{items[0]}|0|12|name|open,{items[1]}|0|11|name|open", await world.ReadDraftsAsync(Recorded));
        Assert.Contains(ReportRegion.Sent, back.Page, StringComparison.Ordinal);
        Assert.Equal(OpeningOf(asked), OpeningOf(back));
        Assert.DoesNotContain("zqx inteiro", back.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SameReportSentAgainIsTheFirstOne()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var asked = await AskedAsync(world, items[0]);

        var first = await SendAsync(world, items[0], asked, "contato", $"{items[0]}:1");
        var again = await SendAsync(world, items[0], asked, "contato", $"{items[0]}:1");

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (first.Status, again.Status));
        Assert.Equal($"{items[0]}|0|12|contact|open", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task ReportWithNoSentenceOrWithOneTheServerDidNotCutRecordsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var asked = await AskedAsync(world, items[0]);

        var none = await SendAsync(world, items[0], asked, "nome");
        var unknown = await SendAsync(world, items[0], none, "nome", $"{items[0]}:1", $"{items[0]}:9");

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (none.Status, unknown.Status));
        Assert.Contains(ReportRegion.NothingMarked, none.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"nome\" checked", none.Page, StringComparison.Ordinal);
        Assert.Contains(ReportRegion.Outdated, unknown.Page, StringComparison.Ordinal);
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task ReportTheChainDoesNotTakeIsGivenBackWithItsMarks()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var asked = await AskedAsync(world, items[0]);
        await world.RefuseInTheChainAsync("report_recorded");

        var refused = await SendAsync(world, items[0], asked, "outro", $"{items[0]}:1");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains(ReportRegion.NotRecorded, refused.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{items[0]}:1\" checked", refused.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"outro\" checked", refused.Page, StringComparison.Ordinal);
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    // The button sent again from a page that saw fewer readings answers 409 and opens no text, as a block does.
    [DatabaseFact]
    public async Task ReportAskedAgainFromAPageAlreadyAnsweredOpensNoText()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var closed = await world.ScreenAsync(items[0], leaving: Token);

        var first = await world.ScreenAsync(items[0], Fields(closed, ReportRegion.OpenAct), leaving: Token);
        var again = await world.ScreenAsync(items[0], Fields(closed, ReportRegion.OpenAct), leaving: Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (first.Status, again.Status));
        Assert.DoesNotContain("zqx parte", again.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OnlyWhoHasTheItemToAnnotateReportsFromItsPage()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var curator = await world.SecondPersonAsync("Curadoria do acervo");
        var asked = await AskedAsync(world, items[0]);
        var fields = Sent(asked, "nome", $"{items[0]}:1");

        var curating = await world.ScreenAsync(items[0], fields, person: curator, leaving: Token);
        await world.RemoveAssignmentAsync(items[0]);
        var taken = await world.ScreenAsync(items[0], fields, leaving: Token);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (curating.Status, taken.Status));
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData("Curadoria do acervo")]
    public async Task WhoseGrantEndsBetweenTheGateAndTheRecordingIsToldSoAndNothingIsRecorded(string? nowHolds)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var asked = await AskedAsync(world, items[0]);

        var refused = await WhileDraftsAreHeldAsync(
            world,
            () => SendAsync(world, items[0], asked, "nome", $"{items[0]}:1"),
            () => SeededGrants.ChangeAsync(world.Submissions.Database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.Domain), nowHolds));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains(ReportRegion.WithoutGrant, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx parte", refused.Page, StringComparison.Ordinal);
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task ItemEmptiedStillLetsTheOthersOfItsBlockBeReported()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var curator = await world.SecondPersonAsync("Curadoria do acervo");
        var emptied = await new ContentEmptier(world.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(curator), SubmissionWorld.Domain, items[0], EmptyingMotive.RemovalRequestedBySubject, "PROT-2026/0097"), Token);

        var shown = await world.ScreenAsync(items[0], leaving: Token);
        var asked = await AskedAsync(world, items[0]);
        var sent = await SendAsync(world, items[0], asked, "nome", $"{items[1]}:0");

        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        Assert.Contains("id=\"relatar\"", shown.Page, StringComparison.Ordinal);
        Assert.Equal([$"{items[1]}:0"], Pieces().Matches(FormOf(asked)).Select(found => found.Groups[1].Value));
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal($"{items[1]}|0|11|name|open", await world.ReadDraftsAsync(Recorded));
    }

    // The conversation is read whole by who has one item of it, and what they find in any item of it is theirs to report.
    [DatabaseFact]
    public async Task ItemOfAnotherInTheConversationIsReadAndReportedOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        await world.RemoveAssignmentAsync(items[1]);
        var asked = await AskedAsync(world, items[0]);
        var read = await world.ReadDraftsAsync(ItemsRead);

        var first = await SendAsync(world, items[0], asked, "nome", $"{items[1]}:0");
        var again = await SendAsync(world, items[0], asked, "nome", $"{items[1]}:0");

        Assert.Equal([$"{items[0]}:1", $"{items[0]}:2", $"{items[1]}:0"], Pieces().Matches(FormOf(asked)).Select(found => found.Groups[1].Value));
        Assert.Equal($"{items[0]},{items[1]}", read);
        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (first.Status, again.Status));
        Assert.Equal($"{items[1]}|0|11|name|open", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task ReportOfAnotherBlockReadsAndOffersOnlyThatBlock()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", [.. Enumerable.Repeat("zqx inteiro", MaterialBlocks.Size + 1)]);
        await world.RemoveAssignmentAsync(items[^1]);

        var asked = await world.ScreenAsync(items[0], Fields(await world.ScreenAsync(items[0], leaving: Token), ReportRegion.OpenAct, block: "2"), leaving: Token);
        var read = await world.ReadDraftsAsync(ItemsRead);
        var sent = await SendAsync(world, items[0], asked, "nome", $"{items[^1]}:0");

        Assert.Equal([$"{items[^1]}:0"], Pieces().Matches(FormOf(asked)).Select(found => found.Groups[1].Value));
        Assert.Equal($"{items[^1]}", read);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal($"{items[^1]}|0|11|name|open", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task WhoLosesTheConversationBeforeTheRecordingIsToldTheAddressDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        await world.RemoveAssignmentAsync(items[1]);
        var asked = await AskedAsync(world, items[0]);

        var sent = await WhileDraftsAreHeldAsync(world, () => SendAsync(world, items[0], asked, "nome", $"{items[1]}:0"), () => world.RemoveAssignmentAsync(items[0]));

        Assert.Equal(HttpStatusCode.NotFound, sent.Status);
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    [DatabaseFact]
    public async Task ReportAnswersTheSameBytesWhoeverHasTheItem()
    {
        await using var ofBoth = await MarkingWorld.CreateAsync();
        await using var ofAnother = await MarkingWorld.CreateAsync();
        var (_, items) = await ofBoth.MaterialAsync("conversation", Texts);
        var (_, same) = await ofAnother.MaterialAsync("conversation", Texts);
        _ = (await ofBoth.SecondPersonAsync(), await ofAnother.SecondPersonAsync());
        await ofAnother.RemoveAssignmentAsync(same[1]);

        var (ofThePair, ofTheOther) = (await AnswersAsync(ofBoth, items), await AnswersAsync(ofAnother, same));

        Assert.Equal(items, same);
        Assert.Equal(ofThePair, ofTheOther);
    }

    [DatabaseFact]
    public async Task ItemOfAConversationThePersonHasNothingOfIsNeverReported()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var (_, outside) = await world.MaterialAsync("conversation", Texts);
        await world.RemoveAssignmentAsync(outside[0]);
        await world.RemoveAssignmentAsync(outside[1]);
        var asked = await AskedAsync(world, items[0]);

        var opened = await world.ScreenAsync(outside[0], Fields(asked, ReportRegion.OpenAct), leaving: Token);
        var sent = await SendAsync(world, outside[0], asked, "nome", $"{outside[0]}:1");
        var missing = await SendAsync(world, 999_999, asked, "nome", $"{outside[0]}:1");
        var forged = await SendAsync(world, items[0], asked, "nome", $"{outside[0]}:1");
        var unknown = await SendAsync(world, items[0], forged, "nome", "999999:1");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (opened.Status, sent.Status, missing.Status));
        Assert.Equal(Drawn().Replace(missing.Page, ""), Drawn().Replace(sent.Page, ""));
        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (forged.Status, unknown.Status));
        Assert.Equal(Readings().Replace(FormOf(unknown), ""), Readings().Replace(FormOf(forged), ""));
        Assert.DoesNotContain($"{outside[0]}:", FormOf(forged), StringComparison.Ordinal);
        Assert.Equal("", await world.ReadDraftsAsync(Recorded));
    }

    // Every answer to a report of the second item, from the sentences offered to the sending refused and the one recorded, with the tokens drawn for each opening taken out.
    private static async Task<string[]> AnswersAsync(MarkingWorld world, IReadOnlyList<long> items)
    {
        var asked = await AskedAsync(world, items[0]);
        var refused = await SendAsync(world, items[0], asked, "zqx", $"{items[1]}:0");
        var sent = await SendAsync(world, items[0], refused, "nome", $"{items[1]}:0");
        return [.. new[] { asked, refused, sent }.Select(answer => Drawn().Replace($"{answer.Status} {answer.Location} {answer.Page}", "zqx"))];
    }

    /// <summary>Sends while the drafts are held, which the screen reads after the gate and before the report, and lets it go on after the act given.</summary>
    private static async Task<Reply> WhileDraftsAreHeldAsync(MarkingWorld world, Func<Task<Reply>> send, Func<Task> act)
    {
        // The queue reads the drafts too: they are held only once the sending is past it, at the count of its readings.
        await using var counting = await Sql.OpenAsync(world.Submissions.Database.SuperuserConnectionString);
        await using var counted = await HoldAsync(counting, "LOCK TABLE public.custody_event IN ACCESS EXCLUSIVE MODE");
        var sending = send();
        await UntilItWaitsAsync(world, "public.custody_event");
        await using var holder = await Sql.OpenAsync(world.Submissions.Database.SuperuserConnectionString);
        await using var held = await HoldAsync(holder, "LOCK TABLE content.annotation_draft IN ACCESS EXCLUSIVE MODE");
        await counted.CommitAsync(Token);
        await UntilItWaitsAsync(world, "content.annotation_draft");

        await act();
        await held.CommitAsync(Token);
        return await sending;
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statement is a literal of this file, never input.")]
    private static async Task<NpgsqlTransaction> HoldAsync(NpgsqlConnection holder, string statement)
    {
        var held = await holder.BeginTransactionAsync(Token);
        await using var locking = new NpgsqlCommand(statement, holder, held);
        _ = await locking.ExecuteNonQueryAsync(Token);
        return held;
    }

    private static async Task UntilItWaitsAsync(MarkingWorld world, string table)
    {
        var waiting = "SELECT count(*)::text FROM pg_locks l JOIN pg_database d ON d.oid = l.database AND d.datname = current_database() "
            + $"WHERE NOT l.granted AND l.relation = '{table}'::regclass";
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (await world.ReadDraftsAsync(waiting) == "0")
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"The sending did not wait for {table}.");
            await Task.Delay(50, Token);
        }
    }

    private static async Task<Reply> AskedAsync(MarkingWorld world, long item)
    {
        var asked = await world.ScreenAsync(item, Fields(await world.ScreenAsync(item, leaving: Token), ReportRegion.OpenAct), leaving: Token);
        Assert.Equal(HttpStatusCode.OK, asked.Status);
        return asked;
    }

    private static Task<Reply> SendAsync(MarkingWorld world, long item, Reply from, string motive, params string[] pieces) =>
        world.ScreenAsync(item, Sent(from, motive, pieces), leaving: Token);

    private static List<KeyValuePair<string, string>> Sent(Reply from, string motive, params string[] pieces) =>
    [
        .. Fields(from, ReportRegion.SendAct), new(ReportRegion.MotiveField, motive),
        .. pieces.Select(piece => new KeyValuePair<string, string>(ReportRegion.PieceField, piece)),
    ];

    /// <summary>What every form of the region posts: the opening its button sends, the block, the first unless told, the readings the page saw and the act of its button.</summary>
    private static List<KeyValuePair<string, string>> Fields(Reply page, string act, string block = "1") =>
        [new(MaterialText.OpeningKey, OpeningOf(page)), new(MaterialText.BlockKey, block), new(MaterialText.SeenKey, Readings().Match(page.Page).Groups[1].Value), new(MaterialText.ActKey, act)];

    private static string OpeningOf(Reply page) => Assert.Single(Opening().Matches(page.Page)).Groups[1].Value;

    private static string FormOf(Reply page) => Assert.Single(ReportForm().Matches(page.Page)).Value;

    [GeneratedRegex("[0-9a-f]{64}")]
    private static partial Regex Drawn();

    [GeneratedRegex("<form id=\"relato-abrir\".*?name=\"ficha\" value=\"([0-9a-f]{64})\"", RegexOptions.Singleline)]
    private static partial Regex Opening();

    [GeneratedRegex("name=\"leituras\" value=\"([0-9]+)\"")]
    private static partial Regex Readings();

    [GeneratedRegex("<form id=\"relato-formulario\".*?</form>", RegexOptions.Singleline)]
    private static partial Regex ReportForm();

    [GeneratedRegex("name=\"relato-trecho\" value=\"([0-9]+:[0-9]+)\"")]
    private static partial Regex Pieces();

    [GeneratedRegex("type=\"radio\"[^>]* value=\"([a-z]+)\"")]
    private static partial Regex Motives();
}
