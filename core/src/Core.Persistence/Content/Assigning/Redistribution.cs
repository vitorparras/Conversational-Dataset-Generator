using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The new draw of the readings left in a campaign, among who still annotates in it. Its seed is the SHA-256 of the seed of the campaign, the purpose and the number of the draw, joined by a slash:
/// what the confirmation shows is what is written, and nobody picks a draw by asking for another.
/// </summary>
/// <param name="Seed">The seed of the draw.</param>
/// <param name="Left">How many readings were left.</param>
/// <param name="Codes">The code of each person who still annotates.</param>
/// <param name="Given">The items of each person, in the order they work in.</param>
internal sealed record Redistribution(string Seed, int Left, IReadOnlyDictionary<long, string> Codes, IReadOnlyDictionary<long, List<long>> Given)
{
    private const string Purpose = "redistribution";

    /// <summary>How many readings each code would receive, by code.</summary>
    internal IReadOnlyList<KeyValuePair<string, int>> Received() =>
        [.. Given.Where(share => share.Value.Count > 0).Select(share => KeyValuePair.Create(Codes[share.Key], share.Value.Count)).OrderBy(share => share.Key, StringComparer.Ordinal)];

    /// <summary>Draws the readings left as they are now; the scope is of the system. An item that lacks two readings is drawn again for the second, among who did not get the first.</summary>
    internal static async Task<Redistribution> DrawAsync(CustodyScope scope, CampaignDrawing drawing, IReadOnlyList<AssignmentDraw> draws, Bound[] of, CancellationToken cancellationToken)
    {
        var codes = (await RowsAsync(scope, ContentQueries.ReadCampaignReaders, of, row => (Id: row.GetInt64(0), Label: row.GetString(1)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(person => person.Id, person => person.Label);
        var left = await RowsAsync(
            scope, ContentQueries.ReadItemsLeft, of, row => (Item: row.GetInt64(0), Lacking: row.GetInt32(1), Barred: row.GetFieldValue<long[]>(2).ToHashSet()), cancellationToken)
            .ConfigureAwait(false);
        var names = await AssignmentWriting.DrawnNamesAsync(scope, of, cancellationToken).ConfigureAwait(false);
        var seed = SeedOf(draws[0].Seed, draws.Count);
        var given = codes.Keys.ToDictionary(person => person, _ => new List<long>());
        for (var round = 0; left.Any(item => item.Lacking > round); round++)
        {
            var able = left.Where(item => item.Lacking > round && item.Barred.Count < codes.Count).ToDictionary(item => item.Item, item => item.Barred);
            foreach (var (person, items) in drawing.Split(seed, codes, able.ToDictionary(item => item.Key, IReadOnlySet<long> (item) => item.Value), 0, names))
            {
                given[person].AddRange(items);
                foreach (var item in items)
                {
                    _ = able[item].Add(person);
                }
            }
        }

        return new Redistribution(seed, left.Sum(item => item.Lacking), codes, given);
    }

    /// <summary>Writes what each person receives; the answer of the chain that refused one of them, or none.</summary>
    internal async Task<CustodyResult?> WriteAsync(CustodyScope scope, CampaignAct act, long campaign, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> returning = [];
        foreach (var (person, items) in Given.Where(share => share.Value.Count > 0))
        {
            var assignment = new AssignmentAct(CustodyAuthor.Person(act.PersonId), new CustodyItem(CustodyItemKind.Campaign, campaign), act.DomainId, person);
            if (await AssignmentWriting.MakeAsync(scope, assignment, (campaign, Seed, returning), items, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return refused;
            }
        }

        return null;
    }

    private static string SeedOf(string campaign, int draws) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{campaign}/{Purpose}/{draws}"))));
}
