using System.Text.Json.Nodes;
using Core.Persistence.Content;
using Core.Persistence.Migrations;
using Core.Persistence.ServerGuarantees;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The clearance of the items in the copy: the copy carries the clearance of each item for the version it holds, and the load puts it back as it was, though the load is not the
/// transaction that wrote the text, so an item cleared in the database copied is cleared in the database restored. A copy without the clearances is not put back into a database of
/// this version: it comes from a database before them, and goes back into one of its own version, where the step that adds them clears nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredClearanceTests
{
    private const string Table = "content.item_cleared";

    private const string Cleared = "SELECT pg_catalog.string_agg(version, ',' ORDER BY item_id) FROM content.item_cleared";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AnItemClearedInTheCopyComesBackClearedForTheVersionItHolds()
    {
        await using var copied = await CopiedWorld.CreateAsync();
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, Table + ".jsonl"), Token);

        Assert.Equal(ItemTexts.Version, (string?)await InDomainAsync(copied.World.DataSource, Cleared));
        Assert.Equal(ItemTexts.Version, (string?)JsonNode.Parse(Assert.Single(lines))!["version"]);
        Assert.Equal(ItemTexts.Version, (string?)await InDomainAsync(restored.App, Cleared));
    }

    [DatabaseFact]
    public async Task ACopyWithoutTheClearancesIsRefusedBeforeAnythingIsPutBack()
    {
        await using var copied = await CopiedWorld.CreateAsync();
        var manifest = Path.Combine(copied.Folder, "manifest.json");
        var written = JsonNode.Parse(await File.ReadAllTextAsync(manifest, Token))!;
        var files = written["files"]!.AsArray();
        _ = files.Remove(files.Single(file => (string?)file == Table + ".jsonl"));
        await File.WriteAllTextAsync(manifest, written.ToJsonString(), Token);
        File.Delete(Path.Combine(copied.Folder, Table + ".jsonl"));
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync(EmbeddedMigrations.Load());
        await using var app = NpgsqlDataSource.Create(database.AppConnectionString);

        var tip = new RestoreTip(copied.Result.Seal!.Events, copied.Result.Seal.Digest);
        var result = await new RestoreLoader(app, new GuaranteeVerifier(app), TimeProvider.System).LoadAsync(RestoreCopy.Open(copied.Folder), tip, Token);

        Assert.Equal(RestoreOutcome.CopyRefused, result.Outcome);
        Assert.Contains("28 das 29 tabelas", result.Detail, StringComparison.Ordinal);
        Assert.Equal(["none"], await database.FirstColumnAsOwnerAsync("SELECT coalesce(max(state), 'none') FROM public.restore_window"));
    }

    private static async Task<object?> InDomainAsync(NpgsqlDataSource app, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Of(SystemWork.GuaranteeCheck), 1, Token);
        await using var command = transaction.CreateCommand(statement);
        var result = await command.ExecuteScalarAsync(Token);
        await transaction.CommitAsync(Token);
        return result is DBNull ? null : result;
    }
}
