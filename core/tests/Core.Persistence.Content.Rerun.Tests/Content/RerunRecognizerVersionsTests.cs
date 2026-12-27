using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The versions of the recognizer of the new analysis of an item rerun: written in the row of the item in its request, with its conclusion, while the item
/// keeps those of the analysis it came in with; a rerun that asked no new analysis leaves the row with none, and only a row of an item rerun may hold them.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunRecognizerVersionsTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string Resanitized = "texto sanitizado de novo zqx";
    private const string Original = "zqx-model@7|2";
    private const string MostCharacters =
        "zqx@123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx01234567";

    private readonly RerunDatabase database;

    public RerunRecognizerVersionsTests(RerunDatabase database)
    {
        this.database = database;
    }

    [DatabaseTheory]
    [InlineData(Resanitized, RerunOutcome.Replaced)]
    [InlineData(Sanitized, RerunOutcome.Identical)]
    public async Task RerunWithANewAnalysisRecordsItsVersionsInTheQueueAndTheItemKeepsItsOwn(string text, RerunOutcome outcome)
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.AnalysedItemAsync(Sanitized, "zqx-model@7", "2");
        _ = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), Analysed(text, "zqx-model@8", "3"), TestContext.Current.CancellationToken);

        Assert.Equal((outcome, $"{Original};zqx-model@8|3"), (result.Outcome, await rerun.RecognizerVersionsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task NewAnalysisWhoseAnswerGaveNoModelRecordsTheContractAlone()
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.AnalysedItemAsync(Sanitized, "zqx-model@7", "2");
        _ = await rerun.RequestAsync();

        _ = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), Analysed(Resanitized, null, "3"), TestContext.Current.CancellationToken);

        Assert.Equal($"{Original};-|3", await rerun.RecognizerVersionsOfAsync(item));
    }

    [DatabaseFact]
    public async Task RerunWithoutANewAnalysisRecordsThatThereWasNone()
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.AnalysedItemAsync(Sanitized, "zqx-model@7", "2");
        _ = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), RerunCase.Rerunning(Resanitized), TestContext.Current.CancellationToken);

        Assert.Equal((RerunOutcome.Replaced, $"{Original};-|-"), (result.Outcome, await rerun.RecognizerVersionsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task VersionsOfTheMostCharactersAreKept()
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.AnalysedItemAsync(Sanitized, "zqx-model@7", "2");
        _ = await rerun.RequestAsync();

        _ = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), Analysed(Resanitized, MostCharacters, MostCharacters), TestContext.Current.CancellationToken);

        Assert.Equal($"{Original};{MostCharacters}|{MostCharacters}", await rerun.RecognizerVersionsOfAsync(item));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.sanitization_rerun_item SET result = 'refused', refusal = 'failed', contract_version = '3' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET result = 'superseded', contract_version = '3' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = 'zqx-model@8' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = '', contract_version = '3' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = 'zqx-model-8', contract_version = '3' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = 'zqx-model@8', contract_version = '' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = '" + MostCharacters + "9', contract_version = '3' WHERE item_id = @item")]
    [InlineData("UPDATE content.sanitization_rerun_item SET model_version = 'zqx-model@8', contract_version = '" + MostCharacters + "9' WHERE item_id = @item")]
    public async Task VersionsOnARowNotRerunOrOutOfShapeAreRefused(string change)
    {
        var rerun = await database.CaseAsync();
        var item = await rerun.AnalysedItemAsync(Sanitized, "zqx-model@7", "2");
        _ = await rerun.RequestAsync();
        _ = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), RerunCase.Rerunning(Resanitized), TestContext.Current.CancellationToken);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => rerun.ChangeQueueAsync(change, item));

        Assert.Equal((PostgresErrorCodes.CheckViolation, $"{Original};-|-"), (refused.SqlState, await rerun.RecognizerVersionsOfAsync(item)));
    }

    /// <summary>The rerun as <see cref="RerunCase.Rerunning"/> answers it to the target, with the versions of the recognizer of a new analysis.</summary>
    private static Func<RerunSource, Resanitized> Analysed(string text, string? model, string contract) =>
        source => RerunCase.Rerunning(text)(source) with { ModelVersion = model, ContractVersion = contract };
}
