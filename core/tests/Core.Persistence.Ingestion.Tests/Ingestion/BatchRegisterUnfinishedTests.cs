using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using NpgsqlTypes;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The register says of each batch whether the submission that opened it has not ended, the same in the list and in the detail, and a page asks the chain once, by its index of item and
/// step, however many batches it shows.
/// </summary>
[Trait("Category", "Database")]
public sealed class BatchRegisterUnfinishedTests
{
    private const string Index = "custody_event_item_step_idx";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyAnOpenBatchWhoseSubmissionDidNotEndIsUnfinishedInTheListAndInTheDetail()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var stopped = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, 'a');
        var ended = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, 'b');
        await ReviewedBatches.EndSubmissionAsync(world.DataSource, IngestionWorld.Domain, ended, IngestionWorld.Person);
        var rejected = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, 'c');
        _ = await IngestionWorld.RejectAsync(world, rejected, BatchMotives.SubmissionInterrupted);
        var unrecorded = await IngestionWorld.OpenAsync(world);
        var register = new BatchRegister(world.DataSource);

        var listed = await register.ListAsync(new BatchFilter { Actor = ContentActor.Of(SystemWork.GuaranteeCheck), Domains = [IngestionWorld.Domain] }, Token);
        List<BatchEntry?> alone = [];
        foreach (var batch in new[] { unrecorded, rejected, ended, stopped })
        {
            alone.Add(await register.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [IngestionWorld.Domain], batch, Token));
        }

        (long, bool)[] expected = [(unrecorded, false), (rejected, false), (ended, false), (stopped, true)];
        Assert.Equal(expected, listed.Select(entry => (entry.Id, entry.Unfinished)));
        Assert.Equal(expected, alone.Select(entry => (entry!.Id, entry.Unfinished)));
    }

    [DatabaseFact]
    public async Task APageAsksTheChainOnceByItsIndexOfItemAndStep()
    {
        await using var world = await IngestionWorld.CreateAsync();
        foreach (var digit in "abcde")
        {
            _ = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, digit);
        }

        var readings = await ReadingsOfTheChainAsync(world);

        Assert.Equal([(Index, 1L)], readings);
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statement is a constant of the product, never input.")]
    private static async Task<List<(string? Index, long Loops)>> ReadingsOfTheChainAsync(BatchesWorld world)
    {
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, Token);
        // A chain this short is read whole whatever the indexes are; without that the plan tells whether the condition fits the index.
        await using var planner = transaction.CreateCommand("SET LOCAL enable_seqscan = off");
        _ = await planner.ExecuteNonQueryAsync(Token);
        // nosemgrep: sql-concatenation-csharp joins EXPLAIN to a constant of the product, never input.
        await using var command = transaction.CreateCommand("EXPLAIN (ANALYZE, FORMAT JSON) " + ContentQueries.ReadIngestionBatchPage);
        (string Name, NpgsqlDbType Type, object Value)[] values =
        [
            ("state", NpgsqlDbType.Text, DBNull.Value), ("from", NpgsqlDbType.TimestampTz, DBNull.Value), ("until", NpgsqlDbType.TimestampTz, DBNull.Value),
            ("limit", NpgsqlDbType.Integer, 50),
        ];
        foreach (var (name, type, value) in values)
        {
            _ = command.Parameters.AddWithValue(name, type, value);
        }

        using var plan = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(Token))!);
        return [.. ReadingsOf(plan.RootElement[0].GetProperty("Plan"))];
    }

    /// <summary>Every step of the plan that reads the chain, by the index it uses and how many times it ran; a bitmap names its index in the step below it.</summary>
    private static IEnumerable<(string? Index, long Loops)> ReadingsOf(JsonElement step)
    {
        var index = step.TryGetProperty("Index Name", out var named) ? named.GetString() : null;
        var onChain = step.TryGetProperty("Relation Name", out var relation) && relation.GetString() == "custody_event";
        var below = step.TryGetProperty("Plans", out var steps) ? steps.EnumerateArray().SelectMany(ReadingsOf) : [];
        return onChain && step.GetProperty("Node Type").GetString() != "Bitmap Heap Scan" || index?.StartsWith("custody_event", StringComparison.Ordinal) == true
            ? below.Prepend((index, step.GetProperty("Actual Loops").GetInt64()))
            : below;
    }
}
