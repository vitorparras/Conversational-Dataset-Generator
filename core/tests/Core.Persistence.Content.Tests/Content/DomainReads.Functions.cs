using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

internal sealed partial class DomainReads
{
    /// <summary>
    /// What the application may run in the database that reaches the content: a function with the rights of its owner, or one that names a table of the content. A statement of the system outside
    /// <see cref="ContentQueries"/> has no other way there, since the architecture tests refuse it the name of a table. Out of it stay the ones that refuse to run outside a restore, and a yes or no
    /// that is asked of nothing or that a policy or a trigger asks.
    /// </summary>
    private const string Functions =
        """
        SELECT p.proname::text, coalesce(p.proargnames[1:p.pronargs], '{}') FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace AND p.prokind = 'f' AND has_function_privilege(p.oid, 'EXECUTE')
          -- No query can call a trigger or an event trigger, as the two of pgaudit are, and void brings nothing back: leaving them out hides no reading.
          AND p.prorettype NOT IN ('trigger'::regtype, 'event_trigger'::regtype, 'void'::regtype)
          AND (p.prosecdef OR pg_get_functiondef(p.oid) ~ 'content\.') AND p.prosrc !~ 'PERFORM public\.restore_require_open\(\);'
          AND NOT (p.prorettype = 'boolean'::regtype AND (p.pronargs = 0 OR EXISTS (
              SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_policy'::regclass AND d.refclassid = 'pg_proc'::regclass AND d.refobjid = p.oid) OR EXISTS (
              SELECT 1 FROM pg_proc t WHERE t.prorettype = 'trigger'::regtype AND t.prosrc ~ ('public\.' || p.proname || '\('))))
        """;

    /// <summary>The log of events crosses the domains, and who audits it reads no content: these three answer for any domain, and no other function may.</summary>
    private static readonly string[] OfTheLogOfEvents =
    [
        "domain_event_items", // The filter of the log by domain: the kind and the number of each item, never what it holds.
        "event_domain", // The domain of a line of the log: its number alone.
        "label_looked_up", // The code of an annotator a line of the log says was looked up, never whose it is.
    ];

    /// <summary>A reading for each function no query of <see cref="ContentQueries"/> runs and that is not of the log of events, so that a function that comes in is read.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> FunctionsAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(Functions, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            var name = reader.GetString(0);
            if (!OfTheLogOfEvents.Contains(name) && !ContentQueries.All.Values.Any(query => query.Contains($"public.{name}(", StringComparison.Ordinal)))
            {
                found.Add(name, StatementOf(name, [.. reader.GetFieldValue<string[]>(1).Select(argument => argument.Replace("of_", string.Empty, StringComparison.Ordinal))]));
            }
        }

        return found;
    }

    /// <summary>What the function answers beyond what it does with no key, which is the row of zeros of a count.</summary>
    private static string StatementOf(string name, string[] arguments) =>
        $"SELECT * FROM public.{name}({string.Join(", ", arguments.Select(argument => "@" + argument))}) EXCEPT SELECT * FROM public.{name}({string.Join(", ", arguments.Select(_ => "NULL"))})";
}
