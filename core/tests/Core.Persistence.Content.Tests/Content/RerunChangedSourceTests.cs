using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// An old item whose occurrences alone, or whose map alone, change after it was read for the service and before the transaction of the rerun (issue 931): the answer was prepared from
/// what the item no longer holds, so nothing of it is written and the item goes back to the queue without spending a try. The change is written behind the triggers of the table,
/// so the class has a database of its own.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunChangedSourceTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado antigo zqx";
    private const string NewText = "texto sanitizado de novo zqx";

    private readonly RerunDatabase database;

    public RerunChangedSourceTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OldItemWhoseOccurrencesAloneChangeWhileTheAnswerIsPreparedIsGivenBackWithNothingWritten()
    {
        var rerun = await database.CaseAsync();
        var marker = PseudonymizedTexts.Draw(1)[0];
        var item = await rerun.ItemAsync(Sanitized);
        _ = await rerun.RequestAsync();
        var hold = await rerun.TakenAsync();
        var asked = new List<RerunSource>();

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, async (held, _) =>
        {
            asked.Add(held);
            await rerun.ReplaceOccurrencesAsync(item, [new ItemOccurrence(0, 5, "PERSON", OccurrenceDestination.Pseudonymize)]);
            return source => RerunAnswer.Of(Answer([marker])(source));
        }, Token);

        // The raw text and the batch the service was asked for are the ones the item still holds: only its occurrences differ.
        var prepared = Assert.Single(asked);
        Assert.Empty(prepared.Occurrences!);
        Assert.Equal((RerunCase.Raw, new RerunBatchItem(item, false, null)), (prepared.Raw, Assert.Single(prepared.Layout!.Items)));
        Assert.Equal((RerunOutcome.Returned, Sanitized, null, "0,0"), (result.Outcome, await rerun.SanitizedAsync(item), await rerun.PseudonymizedTextAsync(item), await rerun.MapsOfAsync(item)));
        var again = await rerun.TakenAsync();
        Assert.Equal((hold.ItemId, hold.Tries), (again.ItemId, again.Tries));
    }

    [DatabaseFact]
    public async Task OldItemWhoseMapAloneChangesWhileTheAnswerIsPreparedIsGivenBackWithNothingWritten()
    {
        var rerun = await database.CaseAsync();
        var markers = PseudonymizedTexts.Draw(3);
        var (kept, added, behind) = (markers[0], markers[1], markers[2]);
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(kept))).ItemId);
        _ = await rerun.RequestAsync();
        var hold = await rerun.TakenAsync();
        var asked = new List<RerunSource>();

        var result = await rerun.Resanitizer.ResanitizeAsync(hold, async (held, _) =>
        {
            asked.Add(held);
            await rerun.ReplaceMapAsync(item, [Entry(behind)]);
            return source => RerunAnswer.Of(Answer([kept, added])(source));
        }, Token);

        // The occurrences the service was asked for are the ones the item still holds, and its batch is the item alone with the map it held: only its map differs.
        var prepared = Assert.Single(asked);
        Assert.Empty(prepared.Occurrences!);
        Assert.Equal((item, kept), (Assert.Single(prepared.Layout!.Items).ItemId, Assert.Single(prepared.Map!).Marker));
        _ = Assert.NotNull(prepared.Layout.Items[0].MapId);
        Assert.Equal((RerunOutcome.Returned, PseudonymizedTexts.Sanitized, "1,1"), (result.Outcome, await rerun.SanitizedAsync(item), await rerun.MapsOfAsync(item)));
        var entries = await rerun.MapEntriesAsync(item);
        Assert.Equal((true, false), (entries.Contains(behind, StringComparison.Ordinal), entries.Contains(added, StringComparison.Ordinal)));
        var again = await rerun.TakenAsync();
        Assert.Equal((hold.ItemId, hold.Tries), (again.ItemId, again.Tries));
    }

    /// <summary>The rerun to <see cref="NewText"/> pseudonymized with the markers given, each standing for an original of no author.</summary>
    private static Func<RerunSource, Resanitized> Answer(string[] markers) => source =>
        RerunCase.Rerunning(NewText)(source) with { Pseudonymized = PseudonymizedTexts.PseudonymizedOf(markers), Map = [.. markers.Select(Entry)] };

    private static NewMapEntry Entry(string marker) => new(marker, PseudonymizedTexts.OriginalOf(marker), false, OccurrenceDestination.Pseudonymize);
}
