using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// What changes while an entry is written: who leaves the curation is refused, told apart from a privilege the database lacks, and an entry written from a doubt is recorded only with
/// the doubt closed by it.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryEntryCurationTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.glossary_entry";
    private const string Open = "SELECT count(*) FROM content.glossary_doubt WHERE answered_by IS NULL";
    private const string HoldTheEntries = "LOCK TABLE content.glossary_entry IN SHARE MODE";
    private const string HoldTheDoubts = "LOCK TABLE content.glossary_doubt IN SHARE MODE";
    private const string AsTheCopy = "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true); ";
    private const string HoldTheRowOfTheDoubt = AsTheCopy + "SELECT 1 FROM content.glossary_doubt FOR UPDATE";
    private const string ChangeFunction =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "VALUES (3, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação')";

    private static readonly GlossaryDraft Entry = new("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(HoldTheEntries, "SELECT 1")]
    [InlineData(HoldTheEntries, ChangeFunction)]
    [InlineData(HoldTheDoubts, "SELECT 1")]
    [InlineData(HoldTheDoubts, ChangeFunction)]
    [InlineData(HoldTheRowOfTheDoubt, "SELECT 1")]
    [InlineData(HoldTheRowOfTheDoubt, ChangeFunction)]
    public async Task WhoLeavesTheCurationWhileTheEntryIsWrittenRecordsNothing(string hold, string afterTheRevocation)
    {
        await using var world = await ContentWorld.CreateAsync();
        var entry = Entry with { Answers = [await world.RaiseDoubtAsync("zqx-termo")] };

        var recording = await RecordedWhileAsync(
            world, entry, hold, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {Curator} AND domain_id = 1; {afterTheRevocation}");

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.NotCuration), recording);
        Assert.Equal((0L, 1L), (await world.AsSuperuserInDomainAsync(1, Count), await world.AsSuperuserInDomainAsync(1, Open)));
    }

    [DatabaseFact]
    public async Task DoubtThatStopsBeingOpenWhileTheEntryIsWrittenLeavesNoEntry()
    {
        await using var world = await ContentWorld.CreateAsync();
        var entry = Entry with { Answers = [await world.RaiseDoubtAsync("zqx-termo")] };

        var recording = await RecordedWhileAsync(
            world, entry, HoldTheEntries, AsTheCopy + "UPDATE content.glossary_doubt SET term = NULL, dek_epoch = NULL, dek_wrapped = NULL");

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.DoubtNotOpen), recording);
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task EntryThatWouldCloseOnlyPartOfItsDoubtsClosesNoneAndIsNotRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (answered, open) = (await world.RaiseDoubtAsync("zqx-termo"), await world.RaiseDoubtAsync("zqx-termo"));
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, Entry with { Answers = [answered] }, Token)).Outcome);

        var refused = await world.Glossary.RecordAsync(1, Curator, Entry with { Answers = [answered, open] }, Token);
        var counted = (await world.AsSuperuserInDomainAsync(1, Count), await world.AsSuperuserInDomainAsync(1, Open));
        var recorded = await world.Glossary.RecordAsync(1, Curator, Entry with { Answers = [open] }, Token);

        Assert.Equal((GlossaryOutcome.DoubtNotOpen, GlossaryOutcome.Recorded), (refused.Outcome, recorded.Outcome));
        Assert.Equal((1L, 1L), counted);
        Assert.Equal((2L, 0L), (await world.AsSuperuserInDomainAsync(1, Count), await world.AsSuperuserInDomainAsync(1, Open)));
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheCuration()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync("REVOKE INSERT ON content.glossary_entry FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Glossary.RecordAsync(1, Curator, Entry, Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    /// <summary>Sends the entry while what it writes is held, so that it passed the check of who curates before, and lets it go after the statement given.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling test, never input.")]
    private static async Task<GlossaryRecording> RecordedWhileAsync(ContentWorld world, GlossaryDraft entry, string holding, string beforeLetGo)
    {
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand(holding, holder, held))
        {
            _ = await hold.ExecuteNonQueryAsync(Token);
        }

        var recording = world.Glossary.RecordAsync(1, Curator, entry, Token);
        await Contention.UntilSomeoneWaitsAsync(world, 1);
        await using (var last = new NpgsqlCommand(beforeLetGo, holder, held))
        {
            _ = await last.ExecuteNonQueryAsync(Token);
        }

        await held.CommitAsync(Token);
        return await recording;
    }
}
