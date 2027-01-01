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
        "public.restore_conferred_steps", // names the table and reads no row of it
        "public.restore_load", // writes the copy of the data
        "public.restore_told_rows", // only for the conference of a restore, and the application may not run it
    ];

    [Fact]
    public void EveryFunctionOfTheDatabaseThatNamesTheDivergencesGivesNone()
    {
        var naming = EmbeddedMigrations.Load().SelectMany(step => Routine().Matches(step.Sql)).Where(routine => Divergence().IsMatch(routine.Value)).Select(routine => routine.Groups["name"].Value);

        Assert.Equal(GiveNoDivergence, naming.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void FunctionIsReadToItsEndWhateverStartsItsLines()
    {
        const string Sql = "CREATE FUNCTION public.zqx_a(one text) RETURNS bigint\nLANGUAGE sql -- one; whole\nAS $zqx$\nSELECT count(*)\nFROM public.person;\n"
            + "UPDATE content.divergence SET id = id;\n$zqx$;\nCREATE FUNCTION public.zqx_b() RETURNS text\nLANGUAGE sql\nRETURN 'a;b';\nCREATE VIEW public.zqx_c AS\nSELECT id\nFROM content.divergence;\n"
            + "DROP TABLE content.divergence;\n";

        var read = Routine().Matches(Sql).Select(routine => (routine.Groups["name"].Value, Divergence().IsMatch(routine.Value)));

        Assert.Equal([("public.zqx_a", true), ("public.zqx_b", false), ("public.zqx_c", true)], read);
    }

    [GeneratedRegex(@"\bcontent\.divergence\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Divergence();

    // A function or a view, up to its semicolon: the ones in a comment, in a text or in the body between two equal marks do not end it.
    [GeneratedRegex(@"^ *CREATE (OR REPLACE )?(FUNCTION|(MATERIALIZED )?VIEW) (?<name>[\w.]+)(?>--[^\n]*|'[^']*'|(?<quote>\$\w*\$).*?\k<quote>|[^;])*;",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex Routine();
}
