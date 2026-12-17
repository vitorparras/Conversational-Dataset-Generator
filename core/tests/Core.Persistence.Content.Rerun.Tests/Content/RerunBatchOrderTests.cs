using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The raw texts of the batch of an item that holds no map come in the order of the identifiers of its items (issue 931, M7f), even when the table keeps them in another. The class
/// holds this one test, so that its database, made for it alone, keeps the rows in the order they were written, the item of the smaller identifier written last, and reads
/// them in that order unless asked for another.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunBatchOrderTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado antigo zqx";
    private const string OtherRaw = "outro texto bruto zqx";

    private readonly RerunDatabase database;

    public RerunBatchOrderTests(RerunDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task RawTextsOfTheBatchComeInTheOrderOfTheItemsAndNotInTheOrderOfTheTable()
    {
        var rerun = await database.CaseAsync();
        await rerun.ReadsInTheOrderOfTheTableAsync();
        var marker = PseudonymizedTexts.Draw(1)[0];
        await rerun.NextItemIdentifierAsync(900_000_000);
        var later = await rerun.ItemAsync(Sanitized, raw: OtherRaw);
        await rerun.NextItemIdentifierAsync(800_000_000);
        var first = await rerun.ItemAsync(Sanitized);
        Assert.Equal($"{later},{first}", await rerun.TableOrderAsync(first, later));
        _ = await rerun.RequestAsync();
        var seen = new List<RerunSource>();

        _ = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), source =>
        {
            seen.Add(source);
            return RerunCase.Rerunning("texto sanitizado de novo zqx", null)(source) with
            {
                Pseudonymized = PseudonymizedTexts.PseudonymizedOf([marker]),
                Map = [new NewMapEntry(marker, PseudonymizedTexts.OriginalOf(marker), false, OccurrenceDestination.Pseudonymize)],
            };
        }, TestContext.Current.CancellationToken);

        var source = Assert.Single(seen);
        Assert.Equal([first, later], source.Layout!.Items.Select(other => other.ItemId));
        var token = TestContext.Current.CancellationToken;
        var firstRaw = source.ItemId == first ? source.Raw : await source.Reading!.RawAsync(first, token);
        Assert.Equal((RerunCase.Raw, OtherRaw), (firstRaw, await source.Reading!.RawAsync(later, token)));
    }
}
