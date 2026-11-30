using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// A conversation read from memory for the tests of the naming of issue 958. Item 1, with map 11, says "oi ZqxAna" and its map holds ZqxAna; item 2, with map 12, is the message
/// rerun and says "e ZqxAninha?", a name no map holds; the service puts both names in group 4. Any other item says what item 1 says; a map not set is empty, and one set to none
/// does not open. Every map opened, raw text read and question to the service is counted.
/// </summary>
internal sealed class NamingConversation
{
    public const string FirstRaw = "oi ZqxAna";

    public const string OwnRaw = "e ZqxAninha?";

    public const string AnaMarker = "PESSOA_7";

    private const int Group = 4;

    public static OriginalOfKind Ana { get; } = new("ZqxAna", MarkerKind.Person);

    public static OriginalOfKind Aninha { get; } = new("ZqxAninha", MarkerKind.Person);

    public static MessageEntry AnaEntry { get; } = new(AnaMarker, MarkerKind.Person, "ZqxAna", false);

    public static IReadOnlyList<ConversationItem> Items { get; } = [new(1, false, 11), new(2, false, 12)];

    public static MessageText Own { get; } = new(2, 1, OwnRaw, [Person(2, 11)], [new MessageEntry("PESSOA_3", MarkerKind.Person, "ZqxBeto", true)]);

    public static ItemAnalysisResponse Grouped { get; } = new([InGroup(0, 3, 9), InGroup(1, 2, 11)], [], ModelVersion: null);

    public static PseudonymSwap Swap { get; } = new(new TextBoundaries(), (inUseElsewhere, known) => new ConversationMarkers(Draws.Of(), inUseElsewhere, known));

    public static SanitizationRerun Steps { get; } = new(new Sanitizer(new SanitizationSteps([new DestinationsStep()]), new TextBoundaries()));

    public Dictionary<long, IReadOnlyList<MessageEntry>?> Maps { get; } = new() { [11] = [AnaEntry] };

    public ItemAnalysisResponse? Answer { get; set; } = Grouped;

    public List<long> MapsOpened { get; } = [];

    public List<long> RawsRead { get; } = [];

    public List<IReadOnlyList<ItemText>> Asked { get; } = [];

    /// <summary>A person the policy pseudonymizes, at the code points given.</summary>
    public static DecidedOccurrence Person(int start, int end) => new(new Occurrence(start, end, OccurrenceKinds.Person, "PROPN", "nsubj"), Destination.Pseudonymize);

    /// <summary>The steps, the swap, the service and the reading of the items given.</summary>
    public NamingWork Work(IReadOnlyList<ConversationItem> items) => new(Steps, Swap, (texts, _) => AnsweredAsync(texts), Reading(items));

    /// <summary>The items given, with what opens their maps, raw texts and occurrences.</summary>
    public MessageReading Reading(IReadOnlyList<ConversationItem> items) =>
        new(items, (map, _) => OpenedAsync(map), (item, _) => ReadAsync(item), (_, _) => Task.FromResult<IReadOnlyList<DecidedOccurrence>?>([Person(3, 9)]));

    private static GroupedOccurrence InGroup(int text, int start, int end) => new(text, start, end, OccurrenceKinds.Person, "PROPN", "nsubj", Group);

    private Task<ItemAnalysisResponse?> AnsweredAsync(IReadOnlyList<ItemText> texts)
    {
        Asked.Add(texts);
        return Task.FromResult(Answer);
    }

    private Task<IReadOnlyList<MessageEntry>?> OpenedAsync(long map)
    {
        MapsOpened.Add(map);
        return Task.FromResult<IReadOnlyList<MessageEntry>?>(Maps.TryGetValue(map, out var entries) ? entries : []);
    }

    private Task<string?> ReadAsync(long item)
    {
        RawsRead.Add(item);
        return Task.FromResult<string?>(FirstRaw);
    }
}
