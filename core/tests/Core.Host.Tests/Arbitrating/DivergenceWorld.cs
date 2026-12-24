using System.Globalization;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Arbitrating;

/// <summary>
/// The world of the annotation with a second person who annotates and one who arbitrates, all in the domain of the session, and the divergences their readings open by the rule the application
/// composes; the screens are asked as who arbitrates unless another person is given.
/// </summary>
internal sealed class DivergenceWorld : IAsyncDisposable
{
    internal const string CategoryA = "zqx-cat-a";
    internal const string CategoryB = "zqx-cat-b";

    /// <summary>The text of the item, whose first and second words a reading takes as its support.</summary>
    internal const string Words = "zqx-um zqx-dois zqx-tres";

    /// <summary>The first word of the text, in code points.</summary>
    internal static readonly (int Start, int End) FirstWord = (0, 6);

    /// <summary>The second one.</summary>
    internal static readonly (int Start, int End) SecondWord = (7, 15);

    private DivergenceWorld()
    {
    }

    internal required MarkingWorld Marking { get; init; }

    /// <summary>The person of the session of the annotation, who annotates first.</summary>
    internal static long First => SubmissionWorld.Person;

    internal long Second { get; private set; }

    internal long Arbiter { get; private set; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<DivergenceWorld> CreateAsync()
    {
        var world = new DivergenceWorld { Marking = await MarkingWorld.CreateAsync() };
        try
        {
            world.Second = await world.Marking.SecondPersonAsync();
            world.Arbiter = await world.Marking.SecondPersonAsync(PersonFunctions.Arbitration);
            return world;
        }
        catch
        {
            await world.DisposeAsync();
            throw;
        }
    }

    /// <summary>An item of the text of this world, in a batch of its own, assigned to who annotates.</summary>
    internal async Task<long> ItemAsync() => (await Marking.MaterialAsync("comment", Words)).Item;

    /// <summary>Records the reading of the item by the person, with the spans that support it, the whole item when there is none.</summary>
    internal async Task MarkAsync(long item, long person, string category, params (int Start, int End)[] spans)
    {
        var source = Marking.Submissions.DataSource;
        var annotations = new Annotations(source, TimeProvider.System, DivergenceReading.Compare);
        var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(person, SubmissionWorld.Domain, item, Token));
        var row = SeededAnnotations.Row(SubmissionWorld.Domain, person, item, category) with
        {
            Support = AnnotationSupport.LinesOf(spans.Select((span, at) => new AnnotationSupport(item, at + 1, span.Start, span.End, clearance))),
        };
        var recorded = await annotations.RecordAsync(await SeededAnnotations.InOpenCampaignAsync(source, row), Token);
        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
    }

    /// <summary>A new item the two people read into different categories, each with a word of its own as the support, and the divergence that opened.</summary>
    internal async Task<(long Item, long Divergence)> DivergeAsync(long? first = null, long? second = null)
    {
        var item = await ItemAsync();
        await MarkAsync(item, first ?? First, CategoryA, FirstWord);
        await MarkAsync(item, second ?? Second, CategoryB, SecondWord);
        return (item, await DivergenceOfAsync(item));
    }

    /// <summary>The divergence open on the item.</summary>
    internal async Task<long> DivergenceOfAsync(long item) =>
        long.Parse(Assert.Single(await Marking.ReadAsync(Text($"SELECT id::text FROM content.divergence WHERE item_id = {item}"))), CultureInfo.InvariantCulture);

    /// <summary>Makes the next annotation take the number given, so that it is mistaken for no other number of a page.</summary>
    internal Task NumberAnnotationsFromAsync(long number) => Marking.Submissions.Database.ExecuteAsSuperuserAsync(
        Text($"SELECT pg_catalog.setval(pg_catalog.pg_get_serial_sequence('content.annotation', 'id'), {number}, false)"));

    /// <summary>Takes the opening of the divergence back by the days given, and an hour, so that the count of the days does not depend on the instant the test runs.</summary>
    internal Task AgeAsync(long divergence, int days) => Marking.Submissions.Database.ExecuteAsSuperuserAsync(Text(
        $"ALTER TABLE content.divergence DISABLE TRIGGER USER; UPDATE content.divergence SET opened_at = now() - interval '{days} days 1 hour' WHERE id = {divergence}"));

    /// <summary>Makes stale the support of every reading that begins at the place given, as a change of the text does.</summary>
    internal Task StaleAsync(int start) => Marking.Submissions.Database.ExecuteAsSuperuserAsync(Text(
        $"SELECT set_config('app.domain', '{SubmissionWorld.Domain}', false); UPDATE content.annotation_support SET stale_at = now() WHERE span_start = {start}"));

    internal Task<Reply> ListAsync(long? person = null, string query = "") => Marking.AnsweredAsync(ScreenPaths.Divergences + query, person: person ?? Arbiter, leaving: Token);

    internal Task<Reply> PageAsync(long divergence, long? person = null) => Marking.AnsweredAsync(ScreenPaths.DivergenceOf(divergence), person: person ?? Arbiter, leaving: Token);

    /// <summary>Opens the first block of the material of the divergence, as many readings of it already made as given.</summary>
    internal Task<Reply> OpenAsync(long divergence, long seen = 0) => PostAsync(divergence, [new(MaterialText.SeenKey, Text($"{seen}")), new(MaterialText.BlockKey, "1")]);

    /// <summary>Sends the decision, as the form of the page does.</summary>
    internal Task<Reply> DecideAsync(long divergence, string decision, string motive, long? person = null) => PostAsync(
        divergence,
        [new(MaterialText.ActKey, DivergenceScreen.RecordAct), new(DivergenceScreen.DecisionField, decision), new(DivergenceScreen.MotiveField, motive)],
        person);

    public ValueTask DisposeAsync() => Marking.DisposeAsync();

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private Task<Reply> PostAsync(long divergence, KeyValuePair<string, string>[] fields, long? person = null) =>
        Marking.AnsweredAsync(ScreenPaths.DivergenceOf(divergence), fields, person ?? Arbiter, leaving: Token);
}
