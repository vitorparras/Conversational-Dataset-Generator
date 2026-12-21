using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Reporting;

/// <summary>An item of three sentences assigned to two people who annotate, which they report and the curator decides.</summary>
internal sealed class ReportedWorld : IAsyncDisposable
{
    internal const string Text = "zqx 😀 um. zqx dois. zqx tres.";

    /// <summary>The place of each sentence, in code points: the emoji is one of them and two units of the string.</summary>
    internal static readonly (int Start, int End) One = (0, 9);
    internal static readonly (int Start, int End) Two = (10, 19);
    internal static readonly (int Start, int End) Three = (20, 29);
    internal static readonly (int Start, int End) Whole = (0, 29);

    private const string Decided =
        "SELECT concat_ws('|', item_kind, item_id, step, reason, reference, coalesce(actor_person_id::text, 'system')) FROM public.custody_event WHERE sequence > ";

    private long before;

    internal ReportedWorld(AssignmentWorld people, long item)
    {
        People = people;
        Item = item;
        Reports = new PersonalDataReports(people.Content.DataSource, TimeProvider.System);
        Items = new ItemReports(people.Content.DataSource, TimeProvider.System);
    }

    internal AssignmentWorld People { get; }

    internal long Item { get; }

    internal PersonalDataReports Reports { get; }

    internal ItemReports Items { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the one that is returned, which disposes it.")]
    internal static async Task<ReportedWorld> CreateAsync()
    {
        var people = await AssignmentWorld.CreateAsync();
        var item = await people.Content.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", Text), Token);
        await SeededCampaigns.CoverAsync(people.Content.Database.AppConnectionString, 1);
        var (first, second) = (await people.AssignAsync(item, people.First), await people.AssignAsync(item, people.Second));
        Assert.Equal((AssignmentOutcome.Assigned, AssignmentOutcome.Assigned), (first.Outcome, second.Outcome));
        return new ReportedWorld(people, item);
    }

    /// <summary>Reports the spans by the first person, one report each, and counts the events from here on.</summary>
    internal Task<ReportOutcome> ReportAsync(params (int Start, int End)[] spans) => ReportAsync(People.First, ReportMotive.Name, spans);

    internal async Task<ReportOutcome> ReportAsync(long person, ReportMotive motive, params (int Start, int End)[] spans)
    {
        var clearance = await ClearanceAsync(person);
        var marked = spans.Select((span, at) => new AnnotationSupport(Item, at + 1, span.Start, span.End, clearance)).ToList();
        var outcome = await Reports.RecordAsync(new(person, 1, marked, motive), Token);
        before = long.Parse(Assert.Single(await People.Content.Database.FirstColumnAsOwnerAsync("SELECT max(sequence)::text FROM public.custody_event")), System.Globalization.CultureInfo.InvariantCulture);
        return outcome;
    }

    internal async Task<long> ClearanceAsync(long person) =>
        Assert.NotNull(await new Annotations(People.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(person, 1, Item, Token));

    /// <summary>The decision of the curator on the spans.</summary>
    internal Task<ItemDecisionOutcome> DecideAsync(params SpanDecision[] spans) => DecideAsync(People.Curator, spans);

    internal Task<ItemDecisionOutcome> DecideAsync(long person, params SpanDecision[] spans) =>
        Items.DecideAsync(ReplacementOver(People.Content.DataSource, People.Content.Content), new ItemDecision(person, 1, Item, spans), Token);

    internal static PseudonymizedReplacement ReplacementOver(NpgsqlDataSource source, ProtectedContent content) =>
        new(source, content, text => [.. text.EnumerateRunes().Select(point => point.ToString())]);

    internal static SpanDecision Confirmed(string marker, params long[] reports) => new(reports, () => marker);

    internal static SpanDecision Rejected(params long[] reports) => new(reports, DrawMarker: null);

    /// <summary>The text the item holds, opened as the system does.</summary>
    internal async Task<string?> TextAsync() => (await People.Content.Reader.ReadAsync(
        new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.PseudonymizedText, 1, Item), Token)).Text;

    /// <summary>The events recorded since the last report.</summary>
    internal Task<IReadOnlyList<string>> EventsAsync() =>
        People.Content.Database.FirstColumnAsOwnerAsync(Decided + before.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ORDER BY sequence");

    /// <summary>The state of each report, in the order they were made.</summary>
    internal async Task<string?> StatesAsync() =>
        (string?)await People.Content.AsSuperuserInDomainAsync(1, "SELECT string_agg(state, ',' ORDER BY id) FROM content.personal_data_report");

    /// <summary>Raises a doubt about a word of the item, as the first person who annotates.</summary>
    internal async Task<GlossaryDoubtOutcome> DoubtAsync(string term) =>
        await People.Content.Doubts.RaiseAsync(1, People.First, new(Item, await ClearanceAsync(People.First), term), Token);

    /// <summary>Whether each doubt lost its word, the epoch of its key and its key, in the order they were raised; none without a doubt.</summary>
    internal async Task<string?> DoubtsAsync() => await People.Content.AsSuperuserInDomainAsync(
        1, "SELECT string_agg(concat_ws('|', term IS NULL, dek_epoch IS NULL, dek_wrapped IS NULL), ',' ORDER BY id) FROM content.glossary_doubt") as string;

    /// <summary>Everything the database holds of the item and its reports, and the last event.</summary>
    internal async Task<string?> EverythingAsync() => (string?)await People.Content.AsSuperuserInDomainAsync(
        1,
        "SELECT concat_ws('/', (SELECT string_agg(to_jsonb(i)::text, ',' ORDER BY i.id) FROM content.item_text i), (SELECT string_agg(to_jsonb(c)::text, ',') FROM content.item_cleared c), "
        + "(SELECT string_agg(to_jsonb(r)::text, ',' ORDER BY r.id) FROM content.personal_data_report r), (SELECT count(*) FROM content.marker_in_use), "
        + "(SELECT max(sequence) FROM public.custody_event))");

    /// <summary>
    /// Starts the writings while the reports are held, each waiting before the next starts, so that they were allowed before any wrote, and lets the reports go after the statement given.
    /// </summary>
    internal Task TogetherAsync(string beforeLetGo, params Func<Task>[] writings) =>
        HeldAsync("LOCK TABLE content.personal_data_report IN SHARE MODE", beforeLetGo, writings);

    /// <summary>Starts the writings under the lock given, each waiting before the next starts, and lets them go after the statement given.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    internal async Task HeldAsync(string locking, string beforeLetGo, params Func<Task>[] writings)
    {
        await using var holder = await Sql.OpenAsync(People.Content.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand(locking, holder, held))
        {
            _ = await hold.ExecuteNonQueryAsync(Token);
        }

        var started = new List<Task>();
        foreach (var writing in writings)
        {
            started.Add(writing());
            await Contention.UntilSomeoneWaitsAsync(People.Content, started.Count);
        }

        await using (var last = new NpgsqlCommand(beforeLetGo, holder, held))
        {
            _ = await last.ExecuteNonQueryAsync(Token);
        }

        await held.CommitAsync(Token);
        await Task.WhenAll(started);
    }

    public ValueTask DisposeAsync() => People.DisposeAsync();
}
