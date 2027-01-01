using System.Globalization;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// Two domains with something in every table of the content, and a third with nothing, for a test that asks the same of each of them. The guards of the content tables are off from the seeding on, since
/// the rows are written in the state the readings look for and not by the acts that lead there: the database is for reading alone. The sealed columns hold no envelope, and nothing opens them.
/// </summary>
internal static partial class PopulatedDomain
{
    /// <summary>The domain with no content, which the same people may open but one of the two who annotate: what a reading answers there, it did not take from a row of the other two.</summary>
    public const int Empty = 3;

    /// <summary>The names the last digits of the identifiers go through, each row in another state.</summary>
    public const int Turns = 5;

    private const string People =
        """
        INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b'), ('zqx-domain-c');
        INSERT INTO public.person (name, function_name) VALUES ('zqx-p1', 'Anotação'), ('zqx-p2', 'Anotação'), ('zqx-p3', 'Curadoria do acervo'), ('zqx-p4', 'Arbitragem'), ('zqx-p5', 'Anotação');
        INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name)
        SELECT p.id, d.id, now() + interval '30 days', 'zqx', 'zqx-termo/1', p.function_name FROM public.person p CROSS JOIN public.domain d
        WHERE d.id <> 3 OR p.id <> 2;
        UPDATE public.domain_grant SET revoked_at = now(), revoked_by = 'zqx' WHERE person_id = 5;
        """;

    /// <summary>The two domains with content.</summary>
    public static IReadOnlyList<int> Both { get; } = [1, 2];

    /// <summary>The number the identifiers of the domain come after, so that no row of one has the identifier of a row of the other.</summary>
    public static int BaseOf(int domain) => domain * 100;

    /// <summary>Writes the people and the domains.</summary>
    /// <returns>The moment of the seeding, as the database writes it.</returns>
    public static async Task<string> SeedAsync(ScratchDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await database.ExecuteAsSuperuserAsync(People);
        var at = Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT now()::text"));
        foreach (var domain in Both)
        {
            var (d, b, moment) = (Text(domain), Text(BaseOf(domain)), $"'{at}'::timestamptz");
            await database.ExecuteAsSuperuserAsync(Opening(d, Text(BaseOf(domain) + 1)) + Material(d, b, moment) + Annotation(d, b, moment) + Release(d, b, moment));
        }

        return at;
    }

    /// <summary>Takes away everything the domain holds, its events included.</summary>
    public static Task RemoveAsync(ScratchDatabase database, int domain)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.ExecuteAsSuperuserAsync(
            $$"""
            DO $$ DECLARE t regclass; BEGIN
              FOR t IN SELECT c.oid FROM pg_class c WHERE c.relkind = 'r' AND c.relnamespace = 'content'::regnamespace LOOP EXECUTE format('DELETE FROM %s WHERE domain_id = {{domain}}', t); END LOOP;
            END $$;
            ALTER TABLE public.custody_event DISABLE TRIGGER ALL;
            DELETE FROM public.custody_event WHERE item_id BETWEEN {{BaseOf(domain)}} AND {{BaseOf(domain) + 99}};
            ALTER TABLE public.custody_event ENABLE TRIGGER ALL;
            """);
    }

    private static string Opening(string d, string first) =>
        $$"""
        DO $$ DECLARE t regclass; BEGIN
          FOR t IN SELECT c.oid FROM pg_class c WHERE c.relkind = 'r' AND c.relnamespace = 'content'::regnamespace LOOP
            EXECUTE format('ALTER TABLE %s DISABLE TRIGGER ALL', t); EXECUTE format('ALTER TABLE %s ALTER COLUMN id RESTART WITH {{first}}', t);
          END LOOP;
        END $$;
        SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{{d}}', false);

        """;

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
