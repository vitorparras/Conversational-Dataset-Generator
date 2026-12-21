namespace Core.Agreement;

/// <summary>What each person has been given so far: the next item goes to whoever has the least, and the next pair is the one that met the least.</summary>
internal sealed class DrawShares
{
    private readonly List<long> order;
    private readonly Dictionary<long, List<long>> given;
    private readonly Dictionary<(long One, long Other), int> met = [];

    public DrawShares(IReadOnlyDictionary<long, string> people)
    {
        order = [.. people.OrderBy(person => person.Value, StringComparer.Ordinal).Select(person => person.Key)];
        given = people.Keys.ToDictionary(person => person, _ => new List<long>());
    }

    public IReadOnlyList<long> Of(long person) => given[person];

    public void GiveToTwo(long item, IReadOnlySet<long> read)
    {
        var able = order.Where(person => !read.Contains(person)).ToList();
        var pair = able
            .SelectMany((one, index) => able.Skip(index + 1).Select(other => (One: one, Other: other)))
            .OrderBy(two => given[two.One].Count + given[two.Other].Count)
            .ThenBy(two => met.GetValueOrDefault(two))
            .First();
        met[pair] = met.GetValueOrDefault(pair) + 1;
        given[pair.One].Add(item);
        given[pair.Other].Add(item);
    }

    public void GiveToOne(long item, IReadOnlySet<long> read) =>
        given[order.OrderBy(read.Contains).ThenBy(person => given[person].Count).First()].Add(item);
}
