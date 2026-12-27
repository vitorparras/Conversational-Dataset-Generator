using System.Text.RegularExpressions;
using Core.Persistence.Content;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The list of queries is read from the constants of the class, so a query nobody remembered to register is still in it, and one that reads the divergences hides from the person the ones of
/// the items they annotated.
/// </summary>
public sealed partial class ContentQueriesTests
{
    // Each reads the divergences and shows none to who arbitrates, for the reason beside it.
    private static readonly string[] ShowNoDivergenceToAPerson =
    [
        nameof(ContentQueries.InsertDivergence), // writes the divergence
        nameof(ContentQueries.ReadDivergencePair), // the database refuses the resolution of who annotated
        nameof(ContentQueries.ReadUndecidableCounts), // counts
        nameof(ContentQueries.ReadCampaignStandings), // the counts are made over it; alone it names the divergence of every item, and no screen reads it
        nameof(ContentQueries.ReadCampaignProgress), // counts
        nameof(ContentQueries.ReadCampaignAdvance), // counts
        nameof(ContentQueries.ReadLatestCampaign), // says whether any is open
        nameof(ContentQueries.ReadCampaignItems), // what the measures take
        nameof(ContentQueries.ReadItemsStanding), // only how far each item is, of no reading and of no person
        nameof(ContentQueries.ReadCountedCollection), // only how far each item is, of no reading and of no person
        nameof(ContentQueries.ReadSetDigest), // a digest
        nameof(ContentQueries.ReadExportItems), // what the rule of what leaves takes, of no person
        nameof(ContentQueries.ReadExportResolutions), // what the files take, read by the system alone
        nameof(ContentQueries.ReadCopyDivergence), // the copy of the data
    ];

    [Fact]
    public void EveryQueryThatReadsTheDivergencesHidesTheOnesOfTheItemsThePersonAnnotated()
    {
        const string Hidden = "d.item_id NOT IN (" + ContentQueries.ReadItemsAnnotatedBy + ")";

        var hidesNone = ContentQueries.All.Where(query => Divergence().IsMatch(query.Value) && !query.Value.Contains(Hidden, StringComparison.Ordinal)).Select(query => query.Key);

        Assert.Equal(ShowNoDivergenceToAPerson.Order(StringComparer.Ordinal), hidesNone.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryPublicStringConstantOfTheTypeIsInTheList()
    {
        var declared = ContentQueries.Declared(typeof(DeclaresQueries));

        Assert.Equal(
            new Dictionary<string, string> { ["Open"] = "SELECT 1", ["Second"] = "SELECT 2", ["Internal"] = "SELECT 3" },
            declared.ToDictionary());
    }

    [Fact]
    public void FieldsThatAreNotPublicOrInternalStringConstantsAreNotQueries()
    {
        var names = ContentQueries.Declared(typeof(DeclaresQueries)).Keys;

        Assert.DoesNotContain(nameof(DeclaresQueries.NotConstant), names);
        Assert.DoesNotContain(nameof(DeclaresQueries.Number), names);
        Assert.DoesNotContain("Hidden", names);
    }

    [Fact]
    public void ListOfTheSystemHoldsEveryConstantOfTheClass() =>
        Assert.Equal(ContentQueries.Declared(typeof(ContentQueries)).ToDictionary(), ContentQueries.All.ToDictionary());

    [GeneratedRegex(@"\bcontent\.divergence\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Divergence();
}

/// <summary>A class shaped like the list of queries, with what must and what must not be read from it.</summary>
internal static class DeclaresQueries
{
    public const string Open = "SELECT 1";

    public const string Second = "SELECT 2";

    public const int Number = 7;

    internal const string Internal = "SELECT 3";

    private const string Hidden = "SELECT 5";

    public static readonly string NotConstant = string.Concat("SELECT", " 4", Hidden);
}
