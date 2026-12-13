using Core.Boundary.Contracts;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;

namespace Core.Host.Tests;

/// <summary>
/// The versions of the recognizer of the items of one batch, submitted under one model and rerun under another: each item keeps the model of the
/// analysis it came in with, and each of its rows in the queue the model of the new analysis the rerun asked, or none when it asked none. A batch is analysed in one request at the
/// submission, so its items come in under one model; two models in one batch come from the rerun.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunRecognizerVersionsTests
{
    /// <summary>For each item, in the order they came in, model|contract it keeps and then those of each of its rows in the queue, with - for none.</summary>
    private const string Versions =
        "SELECT coalesce(i.model_version, '-') || '|' || coalesce(i.contract_version, '-') || ';' || coalesce(string_agg(coalesce(q.model_version, '-') || '|' "
        + "|| coalesce(q.contract_version, '-'), ';' ORDER BY q.id) FILTER (WHERE q.id IS NOT NULL), '') FROM content.item_text i LEFT JOIN content.sanitization_rerun_item q ON q.item_id = i.id GROUP BY i.id ORDER BY i.id";

    private static readonly (string, string)[] ZqxJoao = [("ZqxJoão", "PERSON"), ("ZqxJoao", "PERSON")];

    private static string Kept => $"zqx-model-7|{ContractVersion.Current}";

    private static string Rerun => $"zqx-model-8|{ContractVersion.Current}";

    [DatabaseFact]
    public async Task ItemsOfABatchRerunWithTheGroupsOfANewAnalysisKeepTheirModelAndRecordTheNewOne()
    {
        var table = Table(PersonOf("ZqxJoão", 1));
        table.ModelVersion = "zqx-model-7";
        await using var rerun = await CreateAsync(table, [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", "e ZqxJoão saiu")]);
        await rerun.World.Submissions.Database.ExecuteAsSuperuserAsync(BeforeTheCoreference);
        table.ModelVersion = "zqx-model-8";

        _ = await rerun.RerunAsync();

        Assert.Equal([$"{Kept};{Rerun}", $"{Kept};{Rerun}"], await rerun.World.Submissions.StoredAsync(Versions));
    }

    [DatabaseFact]
    public async Task MessageRerunWithTheNamesOfANewAnalysisRecordsItsModel()
    {
        var table = Table(PersonOf("ZqxCarla", 2), PersonOf("ZqxJoão", 1));
        table.ModelVersion = "zqx-model-7";
        await using var rerun = await CreateAsync(table, [("ZQXANA", "ZqxCarla chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")], ZqxJoao);
        var holds = await rerun.HoldAllAsync();
        table.ModelVersion = "zqx-model-8";
        table.Forget();

        var result = await rerun.ResanitizeAsync(holds[1]);

        Assert.Equal((RerunOutcome.Replaced, 1), (result.Outcome, table.Calls));
        Assert.Equal($"{Kept};{Rerun}", (await rerun.World.Submissions.StoredAsync(Versions))[1]);
    }

    [DatabaseFact]
    public async Task ItemsRerunWithoutANewAnalysisRecordThatThereWasNone()
    {
        var table = Table(PersonOf("ZqxJoão", 1));
        table.ModelVersion = "zqx-model-7";
        await using var rerun = await CreateAsync(table, [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", "e ZqxJoão saiu")]);
        table.ModelVersion = "zqx-model-8";
        table.Forget();

        var progress = await rerun.RerunAsync();

        Assert.Equal((2L, 0), (progress.Identical, table.Calls));
        Assert.Equal([$"{Kept};-|-", $"{Kept};-|-"], await rerun.World.Submissions.StoredAsync(Versions));
    }
}
