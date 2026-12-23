using System.Text.RegularExpressions;
using Core.Persistence.Migrations;

namespace Core.Persistence.Tests.Content;

/// <summary>Each function and view of the database that names the divergences is in the list, so a new one is only accepted with the reason it gives none of an item the person annotated.</summary>
public sealed partial class DivergenceRoutinesTests
{
    // For the reason beside it, from the list of queries or from anywhere else that calls it.
    private static readonly string[] GiveNoDivergence =
    [
        "public.arbitration_readings", // hides by itself the ones of the items the person annotated
        "public.divergence_lower_first", // only which of the two readings comes first
        "public.event_item_sources", // names the table and reads no row of it
        "public.refuse_resolution_by_an_author", // a trigger
        "public.restore_load", // writes the copy of the data
    ];

    [Fact]
    public void EveryFunctionOfTheDatabaseThatNamesTheDivergencesGivesNone()
    {
        var naming = EmbeddedMigrations.Load().SelectMany(step => Routine().Matches(step.Sql)).Where(routine => Divergence().IsMatch(routine.Value)).Select(routine => routine.Groups["name"].Value);

        Assert.Equal(GiveNoDivergence, naming.Distinct().Order(StringComparer.Ordinal));
    }

    [GeneratedRegex(@"\bcontent\.divergence\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Divergence();

    // A function or a view, up to the statement that comes after it.
    [GeneratedRegex(@"^ *CREATE (OR REPLACE )?(FUNCTION|(MATERIALIZED )?VIEW) (?<name>[\w.]+).*?(?=^(CREATE|ALTER|DROP|GRANT|REVOKE|INSERT|UPDATE|DELETE|SELECT|DO|COMMENT) |\z)",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex Routine();
}
