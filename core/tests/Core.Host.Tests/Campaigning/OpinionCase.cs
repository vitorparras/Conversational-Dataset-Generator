using Core.Annotation;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests.Campaigning;

/// <summary>The opinions the tests of the screen draw, each given by the rule of production over the items of a campaign.</summary>
internal static class OpinionCase
{
    internal const int Limit = 5;
    internal const string Context = "zqx-motivo";

    internal static readonly Taxonomy InForce = new("zqx-2", [], [], [new TaxonomyOption(Context, "Zqx falta contexto")]);

    /// <summary>
    /// An opinion as the first ones were kept, over forty items decided and ten resolved: its text says neither how many items were read more than once, as counted, nor how far its counts are held back.
    /// </summary>
    internal static readonly KeptOpinion OfBefore = new(
        """{"closed":true,"every_reading":true,"none_open":true,"every_reason":true,"measured":true,"counts":{"settled":40,"unread":0,"partial":0,"open":0,"resolved":10,"excluded":{},"pending_told_alike":true,"items_told_alike":true,"read_twice":50}}""",
        new string('a', 64),
        new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));

    /// <summary>So many items from the first given on, each read by the two it was asked of, who decided alike.</summary>
    internal static IEnumerable<StandingItem> Settled(int first, int count) => Items(first, count, new StandingItem(0, 2, 2) { Decided = true });

    /// <summary>So many items from the first given on, each as the one given.</summary>
    internal static IEnumerable<StandingItem> Items(int first, int count, StandingItem like) => Enumerable.Range(first, count).Select(id => like with { Id = id });

    /// <summary>The items no one decided, for the reason given.</summary>
    internal static IEnumerable<StandingItem> Undecided(int first, int count) => Items(first, count, new StandingItem(0, 2, 2) { Reasons = [Context] });

    /// <summary>The items whose divergence was resolved by choosing neither reading.</summary>
    internal static IEnumerable<StandingItem> NeitherFits(int first, int count) => Items(first, count, new StandingItem(0, 2, 2) { Diverged = true, Chosen = false });

    internal static IEnumerable<StandingItem> Emptied(int first, int count) => Items(first, count, new StandingItem(0, 2, 2) { Emptied = true });

    internal static IEnumerable<StandingItem> Open(int first, int count) => Items(first, count, new StandingItem(0, 2, 2) { Diverged = true, Decided = true });

    internal static IEnumerable<StandingItem> Unread(int first, int count) => Items(first, count, new StandingItem(0, 2, 0));

    /// <summary>The opinion on the items of a closed campaign, as the screen reads it.</summary>
    /// <param name="byTheEvaluation">Whether who evaluates reads it; who curates, if not.</param>
    /// <param name="items">Every item of the campaign.</param>
    /// <param name="measured">Whether its last measurement is of the readings as they are.</param>
    /// <param name="current">Whether the set is still the one the opinion is of.</param>
    /// <param name="emptiedSince">How many items, decided by all, were emptied after the progress was last told, which still counts them.</param>
    internal static OpinionView View(bool byTheEvaluation, IEnumerable<StandingItem> items, bool measured = true, bool current = true, int emptiedSince = 0)
    {
        List<StandingItem> all = [.. items];
        var withText = all.Where(item => !item.Emptied).ToList();
        var waiting = withText.Count(item => item.Readers > 0 && item.Readers < item.Asked);
        var pending = withText.Count(item => item.Readers < item.Asked || item is { Diverged: true, Chosen: null });
        var twice = withText.Count(item => item.Readers > 1);
        var text = CampaignOpinion.Judge(new CampaignStanding(Closed: true, all, measured)
        {
            Limit = Limit,
            Told = new ToldCampaign(withText.Count - pending + emptiedSince, waiting, twice + emptiedSince, withText.Count + emptiedSince),
            ReadTwice = twice,
            Others = [],
        });
        var read = new OpinionReading(OpinionOutcome.Done)
        {
            Campaign = new OpinionCampaign(12, 2),
            Kept = [new KeptOpinion(text, new string('a', 64), new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero))],
            IsCurrent = current,
            Items = byTheEvaluation || !current ? [] : all,
            ByTheEvaluation = byTheEvaluation,
        };
        return OpinionView.Of(read, Limit) with { InForce = InForce };
    }
}
