using System.Diagnostics.CodeAnalysis;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The grants behind the tests that are not about grants: each active person holds, in every domain of the database, the function of the registry, written by the owner outside
/// the system (no event of the chain). Run again after a change of function, it revokes the grants that no longer hold the function of the registry and writes new ones.
/// </summary>
internal static class SeededGrants
{
    private const string Revoke =
        "UPDATE public.domain_grant g SET revoked_at = now() FROM public.person p "
        + "WHERE p.id = g.person_id AND g.revoked_at IS NULL AND g.function_name IS DISTINCT FROM p.function_name";

    private const string Grant = """
        INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name)
        SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', p.function_name FROM public.person p CROSS JOIN public.domain d
        WHERE p.active AND p.function_name IN ('Anotação', 'Arbitragem', 'Curadoria do acervo', 'Avaliação')
          AND NOT EXISTS (SELECT 1 FROM public.domain_grant g WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now())
        """;

    private const string GrantByName = """
        INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name)
        SELECT @person, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', @function FROM public.domain d WHERE d.name = @domain
        """;

    private const string RevokeByName =
        "UPDATE public.domain_grant g SET revoked_at = now() FROM public.domain d WHERE d.id = g.domain_id AND d.name = @domain AND g.person_id = @person AND g.revoked_at IS NULL";

    /// <summary>Grants the domain of the name given to the person with the function given, as the owner: a world names its domains and never fixes their identifiers.</summary>
    internal static Task GrantAsync(ScratchDatabase database, long personId, string domain, string function) =>
        RunAsync(database, GrantByName, new("person", personId), new("domain", domain), new("function", function));

    /// <summary>Revokes the grant in force of the domain of the name given to the person, as the owner.</summary>
    internal static Task RevokeAsync(ScratchDatabase database, long personId, string domain) =>
        RunAsync(database, RevokeByName, new("person", personId), new("domain", domain));

    /// <summary>Revokes the grant in force of the domain of the name given to the person and gives them the other function there, when there is one, as the owner.</summary>
    internal static async Task ChangeAsync(ScratchDatabase database, long personId, string domain, string? function)
    {
        await RevokeAsync(database, personId, domain);
        if (function is not null)
        {
            await GrantAsync(database, personId, domain, function);
        }
    }

    // Exactly one row: a domain the world did not create is a mistake of the world, not a grant that silently is not there.
    [SuppressMessage("Security", "CA2100", Justification = "The statement is a literal of the fixture, never input.")]
    private static async Task RunAsync(ScratchDatabase database, string statement, params NpgsqlParameter[] parameters)
    {
        await using var connection = await Sql.OpenAsync(database.OwnerConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        command.Parameters.AddRange(parameters);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The statements, to run as the owner, that leave each active person granted every domain with the function of the registry.</summary>
    internal static string[] FollowingTheRegistry => [Revoke, Grant];
}
