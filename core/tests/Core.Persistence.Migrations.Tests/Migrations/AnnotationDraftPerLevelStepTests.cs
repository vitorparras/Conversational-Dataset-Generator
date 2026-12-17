using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The step that keeps one draft for each level, over a database that already holds drafts of both: each stays as it was, at the level it was marked for, and the other level of its item is then free.</summary>
[Trait("Category", "Database")]
public sealed class AnnotationDraftPerLevelStepTests
{
    private const string Step = "202612170000-annotation-draft-per-level";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task DraftsFromBeforeTheStepStayAtTheirLevelAndTheOtherLevelOfTheirItemIsFree()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync("INSERT INTO public.domain (name) VALUES ('zqx-dominio-a')");
        await database.ExecuteAsSuperuserAsync(Drafted(item: 7, whole: false, "zqx-cat-a"));
        await database.ExecuteAsSuperuserAsync(Drafted(item: 8, whole: true, "zqx-cat-b"));
        var before = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsSuperuserAsync(Drafted(item: 7, whole: true, "zqx-cat-c")));

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());
        var held = await DraftsAsync(database);
        await database.ExecuteAsSuperuserAsync(Drafted(item: 7, whole: true, "zqx-cat-c"));
        var again = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsSuperuserAsync(Drafted(item: 7, whole: false, "zqx-cat-c")));

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal("7:false:zqx-cat-a,8:true:zqx-cat-b", held);
        Assert.Equal("7:false:zqx-cat-a,7:true:zqx-cat-c,8:true:zqx-cat-b", await DraftsAsync(database));
        Assert.All([before, again], refused => Assert.Equal((PostgresErrorCodes.UniqueViolation, "annotation_draft_one_for_each"), (refused.SqlState, refused.ConstraintName)));
    }

    // Written with the references set aside, as the load of a copy puts it back.
    private static string Drafted(long item, bool whole, string category) =>
        "BEGIN; SET LOCAL session_replication_role = replica; INSERT INTO content.annotation_draft (domain_id, person_id, item_id, undecided, principal_tied, categories, whole) "
        + $"VALUES (1, 1, {item}, false, false, '{category}', {(whole ? "true" : "false")}); COMMIT";

    // Read as the superuser, past the row policy of the domain.
    private static async Task<string?> DraftsAsync(ScratchDatabase database)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand("SELECT string_agg(concat_ws(':', item_id, whole::text, categories), ',' ORDER BY item_id, whole) FROM content.annotation_draft", connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
