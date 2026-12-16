using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>Who leaves the curation while their entry is written: the database refuses it, and the refusal is told apart from a privilege the database lacks.</summary>
[Trait("Category", "Database")]
public sealed class GlossaryEntryCurationTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.glossary_entry";

    private static readonly GlossaryDraft Entry = new("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData(
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "VALUES (3, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Anotação')")]
    public async Task WhoLeavesTheCurationWhileTheEntryIsWrittenRecordsNothing(string afterTheRevocation)
    {
        await using var world = await ContentWorld.CreateAsync();

        var recording = await RecordedWhileAsync(world, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {Curator} AND domain_id = 1; {afterTheRevocation}");

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.NotCuration), recording);
        Assert.Equal(0L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheCuration()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync("REVOKE INSERT ON content.glossary_entry FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Glossary.RecordAsync(1, Curator, Entry, Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    /// <summary>Sends the entry while the table is held, so that it passed the check of who curates before it is written, and lets the table go after the statement given.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling test, never input.")]
    private static async Task<GlossaryRecording> RecordedWhileAsync(ContentWorld world, string beforeLetGo)
    {
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand("LOCK TABLE content.glossary_entry IN SHARE MODE", holder, held))
        {
            _ = await hold.ExecuteNonQueryAsync(Token);
        }

        var recording = world.Glossary.RecordAsync(1, Curator, Entry, Token);
        await Contention.UntilSomeoneWaitsAsync(world, 1);
        await using (var last = new NpgsqlCommand(beforeLetGo, holder, held))
        {
            _ = await last.ExecuteNonQueryAsync(Token);
        }

        await held.CommitAsync(Token);
        return await recording;
    }
}
