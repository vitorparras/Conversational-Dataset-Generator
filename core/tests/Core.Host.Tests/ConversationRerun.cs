using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// A conversation submitted with steps that forgot some of its names, as a version that removed too much, rerun with the steps in force (issue 958): the recognizer of the table answers
/// the submission and the rerun, and the world reads what the rerun opened and wrote.
/// </summary>
internal sealed class ConversationRerun : IAsyncDisposable
{
    /// <summary>The word a message holds for the step of the submission to forget the names of it.</summary>
    internal const string Cut = "zqxcorta";

    /// <summary>Takes from every item what the coreference gave it, as an item stored before it holds.</summary>
    internal const string BeforeTheCoreference =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; ALTER TABLE content.reversal_map DISABLE TRIGGER USER; ALTER TABLE content.item_marker DISABLE TRIGGER USER; "
        + "DELETE FROM content.item_marker; DELETE FROM content.reversal_map; UPDATE content.item_text SET pseudonymized_text = NULL; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.reversal_map ENABLE TRIGGER USER; ALTER TABLE content.item_marker ENABLE TRIGGER USER";

    private const string WaitingOnALock = "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'";

    private const string Reads = "('raw_text_read', 'occurrences_read', 'sanitized_text_read', 'reversal_entries_read', 'item_resanitized')";

    private static readonly Regex Marker = new("(PESSOA|LUGAR)_[0-9]+", RegexOptions.None, TimeSpan.FromSeconds(1));

    private readonly RerunAnswers answers = new();

    private ConversationRerun(RerunWorld world, GroupTableRecognizer recognizer)
    {
        World = world;
        Recognizer = recognizer;
    }

    internal RerunWorld World { get; }

    internal GroupTableRecognizer Recognizer { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The conversation of the messages, submitted with steps that forget, in each message holding the cut, the names of the kinds given.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The conversation takes the world it is given and lets go of it with itself.")]
    internal static async Task<ConversationRerun> CreateAsync(GroupTableRecognizer recognizer, (string Author, string Text)[] messages, params (string Word, string Kind)[] forgotten)
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(messages));
        return new(await RerunWorld.CreateAsync(recognizer, request, new SanitizationSteps([new DestinationsStep(), new ForgetStep("zqx_corte", forgotten)])), recognizer);
    }

    /// <summary>The steps in force, with one more that forgets, in every message, the names given.</summary>
    internal static SanitizationSteps InForceForgetting(params (string Word, string Kind)[] forgotten) =>
        new([.. CompositionRoot.StepsOf().Steps, new ForgetStep("zqx_esquece", forgotten) { Everywhere = true }]);

    /// <summary>The marker of each item, the one the text of each holds, in the order the items came in.</summary>
    internal static string MarkerOf(string text) => Assert.Single(Marker.Matches(text)).Value;

    /// <summary>The recognizer of the table, finding the words given.</summary>
    internal static GroupTableRecognizer Table(params GroupTableRecognizer.Word[] words)
    {
        var table = new GroupTableRecognizer();
        table.Words.AddRange(words);
        return table;
    }

    /// <summary>A person of the table, found in every text, in the group given.</summary>
    internal static GroupTableRecognizer.Word PersonOf(string value, int group) => new(value, "PERSON", group);

    /// <summary>The markers a text holds, in its order.</summary>
    internal static string[] MarkersOf(string text) => [.. Marker.Matches(text).Select(match => match.Value)];

    internal Task<string[]> TextsAsync() => SealedColumns.OpenedAsync(World.Submissions, ContentColumns.PseudonymizedText, "item_text");

    internal async Task<long[]> ItemsAsync() =>
        [.. (await World.Submissions.StoredAsync("SELECT id::text FROM content.item_text ORDER BY id")).Select(id => long.Parse(id, CultureInfo.InvariantCulture))];

    /// <summary>The map in force of each item, in the order the items came in.</summary>
    internal async Task<long[]> MapsAsync() =>
        [.. (await World.Submissions.StoredAsync("SELECT id::text FROM content.reversal_map WHERE emptied_at IS NULL ORDER BY item_id"))
            .Select(id => long.Parse(id, CultureInfo.InvariantCulture))];

    /// <summary>Every map and every marker, byte for byte.</summary>
    internal async Task<string> StoredMapsAsync() => string.Join("\n", await World.Submissions.StoredAsync(
        "(SELECT id || ':' || coalesce(emptied_at::text, '') || ':' || encode(entries, 'hex') FROM content.reversal_map ORDER BY id) "
        + "UNION ALL (SELECT item_id || ':' || marker || ':' || author FROM content.item_marker ORDER BY item_id, marker)"));

    /// <summary>The marker the author of the item stands for.</summary>
    internal async Task<string> AuthorMarkerAsync(long item) =>
        Assert.Single(await World.Submissions.StoredAsync($"SELECT marker FROM content.item_marker WHERE item_id = {item} AND author"));

    /// <summary>The last event of the chain, for the reads after it.</summary>
    internal async Task<long> MarkAsync() =>
        long.Parse(Assert.Single(await World.Submissions.Database.FirstColumnAsOwnerAsync("SELECT coalesce(max(sequence), 0)::text FROM public.custody_event")), CultureInfo.InvariantCulture);

    /// <summary>The reads of a text or a map after the mark, and the reruns, in the order of the chain: the step, the row and whether the system was the author.</summary>
    internal async Task<string[]> ReadsAsync(long since) =>
        [.. await World.Submissions.Database.FirstColumnAsOwnerAsync(
            $"SELECT step || ':' || item_id || ':' || actor_system FROM public.custody_event WHERE sequence > {since} AND step IN {Reads} ORDER BY sequence")];

    /// <summary>Reruns every item by the queue, with the steps given, and returns the progress when nothing waits.</summary>
    internal async Task<RerunProgress> RerunAsync(SanitizationSteps? steps = null)
    {
        var rerun = await World.RequestAsync(steps ?? CompositionRoot.StepsOf());
        await DrainAsync(steps);
        return await World.ProgressAsync(rerun);
    }

    /// <summary>Starts one worker over the queue and waits until nothing waits for it.</summary>
    internal async Task DrainAsync(SanitizationSteps? steps = null)
    {
        await World.StartAsync(RerunOf(steps), use: (null, () => Recognizer));
        await World.IdleAsync();
    }

    /// <summary>Asks for the rerun with the steps given and holds every item of it, in the order the queue gives them.</summary>
    internal async Task<List<RerunHold>> HoldAllAsync(SanitizationSteps? steps = null)
    {
        var listed = steps ?? CompositionRoot.StepsOf();
        _ = await World.RequestAsync(listed);
        var holds = new List<RerunHold>();
        while (await World.Queue.TakeAsync(SubmissionWorld.Domain, listed.Version, Token) is { } hold)
        {
            holds.Add(hold);
        }

        return [.. holds.OrderBy(hold => hold.ItemId)];
    }

    /// <summary>Reruns the held item as one worker does.</summary>
    internal Task<RerunResult> ResanitizeAsync(RerunHold hold, SanitizationSteps? steps = null)
    {
        var resanitizer = CompositionRoot.ResanitizerOf(World.Submissions.DataSource, World.Submissions.Content, World.Clock);
        var (rerun, swap) = (RerunOf(steps), CompositionRoot.SwapOf());
        return resanitizer.ResanitizeAsync(
            hold,
            (held, token) => answers.PreparedAsync(rerun, swap, () => Recognizer, held, token),
            Token);
    }

    /// <summary>Reruns the held item as one worker does, or as the worker given, the test doing what it gives after the answer is prepared and before the transaction.</summary>
    internal Task<RerunResult> ResanitizeMeanwhileAsync(RerunHold hold, Func<Task> meanwhile, RerunAnswers? worker = null)
    {
        var resanitizer = CompositionRoot.ResanitizerOf(World.Submissions.DataSource, World.Submissions.Content, World.Clock);
        var (rerun, swap) = (RerunOf(null), CompositionRoot.SwapOf());
        return resanitizer.ResanitizeAsync(
            hold,
            async (held, token) =>
            {
                var answer = await (worker ?? answers).PreparedAsync(rerun, swap, () => Recognizer, held, token);
                await meanwhile();
                return answer;
            },
            Token);
    }

    /// <summary>
    /// Starts the reruns while no marker can be won, waits until each of them waits for one, inside its transaction, and lets them go on.
    /// One that ends before that fails the test at once, with its own error when it has one.
    /// </summary>
    internal async Task<RerunResult[]> WhileNoMarkerIsWonAsync(params Func<Task<RerunResult>>[] reruns)
    {
        await using var holder = new NpgsqlConnection(World.Submissions.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using (var locking = new NpgsqlCommand("LOCK TABLE content.marker_in_use IN SHARE MODE", holder, held))
        {
            _ = await locking.ExecuteNonQueryAsync(Token);
        }

        Task<RerunResult>[] running = [.. reruns.Select(rerun => rerun())];
        var ended = Task.WhenAny(running);
        await using var watcher = new NpgsqlConnection(World.Submissions.Database.SuperuserConnectionString);
        await watcher.OpenAsync(Token);
        await using var count = new NpgsqlCommand(WaitingOnALock, watcher);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await count.ExecuteScalarAsync(Token))! < running.Length)
        {
            if (ended.IsCompleted)
            {
                var early = await await ended;
                Assert.Fail($"A rerun ended as {early.Outcome} before it waited for a marker.");
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, "The reruns did not wait for a marker.");
            await Task.Delay(50, Token);
        }

        await held.CommitAsync(Token);
        return await Task.WhenAll(running);
    }

    /// <summary>Empties the item, as the curation does at the request of the person it speaks of.</summary>
    internal async Task EmptyAsync(long item)
    {
        await World.Submissions.Database.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-curadora', 'Curadoria do acervo')", .. SeededGrants.FollowingTheRegistry]);
        var curators = await World.Submissions.Database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-curadora'");
        var curator = long.Parse(Assert.Single(curators), CultureInfo.InvariantCulture);
        var emptied = await new ContentEmptier(World.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(CustodyAuthor.Person(curator), SubmissionWorld.Domain, item, EmptyingMotive.RemovalRequestedBySubject, "PROT-2026/0097"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    public ValueTask DisposeAsync() => World.DisposeAsync();

    private static SanitizationRerun RerunOf(SanitizationSteps? steps) => new(new Sanitizer(steps ?? CompositionRoot.StepsOf(), new TextBoundaries()));

    /// <summary>A step that forgets the names given, each of its kind: in the messages holding the cut, or in every message.</summary>
    internal sealed class ForgetStep(string name, IReadOnlyCollection<(string Word, string Kind)> forgotten) : ISanitizationStep
    {
        private static readonly TextBoundaries Boundaries = new();

        public string Name => name;

        public int Version => 1;

        public StepScope? Scope { get; } = new("os nomes esquecidos pelo teste", "o resto");

        internal bool Everywhere { get; init; }

        public IReadOnlyList<SanitizationEdit> Edits(StepInput input) =>
            Everywhere || input.Text.Contains(Cut, StringComparison.Ordinal)
                ?
                [
                    .. input.Occurrences.Where(decided => forgotten.Contains((Boundaries.Slice(input.Text, decided.Occurrence), decided.Occurrence.Kind)))
                        .OrderBy(decided => decided.Occurrence.Start)
                        .Select(decided => new SanitizationEdit(decided.Occurrence.Start, decided.Occurrence.End, SanitizationMarker.Data)),
                ]
                : [];
    }
}
