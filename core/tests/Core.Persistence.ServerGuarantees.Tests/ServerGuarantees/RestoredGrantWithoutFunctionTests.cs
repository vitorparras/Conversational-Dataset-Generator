using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The function a grant requires holds from the moment the database took it, and that moment is the database's own: the load of a restore puts back a grant without function written,
/// in the database the copy came from, after the moment the database restored into took it, as every guard of the restore lets its load through.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredGrantWithoutFunctionTests
{
    private const string Rows = "SELECT purpose FROM public.domain_grant WHERE function_name IS NULL ORDER BY id";

    private static readonly string[] Purposes = ["zqx-finalidade-sem-funcao"];

    private static readonly string[] Written =
    [
        "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_function_required",
        "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference) "
            + "SELECT p.id, d.id, now() + interval '1 hour', now() + interval '30 days', 'zqx-finalidade-sem-funcao', 'zqx-termo/9' "
            + "FROM public.person p, public.domain d WHERE p.name = 'zqx-gone' AND d.name = 'zqx-domain-a'",
        "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_function_required",
    ];

    [DatabaseFact]
    public async Task RestorePutsBackAGrantWithoutFunctionWrittenAfterTheRestoredDatabaseTookIt()
    {
        await using var copied = await CopiedWorld.CreateAsync(beforeCopy: Written);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        Assert.Equal(Purposes, await restored.Database.FirstColumnAsOwnerAsync(Rows));
    }
}
