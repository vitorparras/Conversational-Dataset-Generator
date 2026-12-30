using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The swap of an item rerun (issue 102, F3): each mention of the new sanitized text is matched by its original to the marker it had in the map of the item, the author keeps the marker
/// of the author, a marker that stood for two originals stands for both, and an original the map does not hold gets a marker of its own, none the map holds nor one another batch holds.
/// </summary>
public sealed class RerunSwappingTests
{
    private const string Raw = "ZQX-FAKE-PERSON-1 liga (00) 90000-0000";
    private const string Original = "ZQX-FAKE-PERSON";
    private const string Author = "PESSOA_00000007";
    private const string Mentioned = "PESSOA_00000009";

    [Fact]
    public void KnownOriginalKeepsItsMarkerAndTheAuthorKeepsTheAuthorMarker()
    {
        var produced = Rerun(Entry(Author, "ZQXANA", true), Entry(Mentioned, Original));

        Assert.Equal($"{Mentioned}-1 liga [contato]", produced.Pseudonymized);
        Assert.Equal([$"{Author}:ZQXANA:True", $"{Mentioned}:{Original}:False"], Entries(produced));
    }

    [Fact]
    public void MarkerOfTwoOriginalsStandsForBoth()
    {
        var produced = Rerun(Entry(Mentioned, "ZQXZE"), Entry(Mentioned, Original));

        Assert.Equal($"{Mentioned}-1 liga [contato]", produced.Pseudonymized);
    }

    [Fact]
    public void OriginalTheMapDoesNotHoldGetsAMarkerOfItsOwn()
    {
        var produced = Rerun(Entry(Mentioned, "ZQXZE"));

        var marker = produced.Pseudonymized![..Mentioned.Length];
        Assert.Equal(($"{marker}-1 liga [contato]", true, false), (produced.Pseudonymized, marker.StartsWith("PESSOA_", StringComparison.Ordinal), marker == Mentioned));
        Assert.Contains($"{marker}:{Original}:False", Entries(produced));
    }

    // The original is new to the item and another message holds it under a marker of its own, which the rerun does not see: both mentions of it share a new marker, drawn without the
    // markers another batch holds, and none of the map.
    [Fact]
    public void NewOriginalAnotherMessageHoldsGetsOneMarkerOfItsOwnForBothMentions()
    {
        const string twice = "ZQX-FAKE-PERSON-1 liga ZQX-FAKE-PERSON-2 no (00) 90000-0000";
        const string elsewhere = "PESSOA_00000011";
        Func<Marker, bool>? inUse = null;
        var swap = new PseudonymSwap(new TextBoundaries(), (taken, known) =>
        {
            inUse = taken;
            return new ConversationMarkers(new MarkerDraw(), taken, known);
        });
        var second = "ZQX-FAKE-PERSON-1 liga ".Length;
        var held = new RerunSource(twice, [Person(0), Person(second)], "texto antigo zqx", null)
        {
            ItemId = 1,
            Map = [Entry(Mentioned, "ZQXZE")],
            Taken = new HashSet<string>([elsewhere], StringComparer.Ordinal),
        };

        var produced = Assert.IsType<Resanitized>(DecidedItemTexts.Rerun(Steps(), swap, held));

        var marker = produced.Pseudonymized![..Mentioned.Length];
        Assert.Equal(($"{marker}-1 liga {marker}-2 no [contato]", false, false), (produced.Pseudonymized, marker == Mentioned, marker == elsewhere));
        Assert.Equal([$"{marker}:{Original}:False"], Entries(produced));
        Assert.Equal((true, false), (inUse!(new Marker(MarkerKind.Person, 11)), inUse(new Marker(MarkerKind.Person, 9))));
    }

    // The map was written by steps that left the mention as it came; the steps in force repair its letters, and it keeps the marker the map gives the text it has in the raw one.
    [Fact]
    public void MentionAStepRewritesKeepsTheMarkerOfItsRawText()
    {
        const string misread = "ZqxbrÃ£o";
        var held = new RerunSource(misread + " liga (00) 90000-0000", [new ItemOccurrence(0, 8, "PERSON", OccurrenceDestination.Pseudonymize)], "texto antigo zqx", null)
        {
            ItemId = 1,
            Map = [Entry(Mentioned, misread)],
        };

        var produced = Assert.IsType<Resanitized>(DecidedItemTexts.Rerun(Steps(), CompositionRoot.SwapOf(), held));

        Assert.Equal($"{Mentioned} liga [contato]", produced.Pseudonymized);
    }

    /// <summary>The mention that touches an address keeps its marker, whether the map holds the whole address or, written before, only the piece the mention covers.</summary>
    [Theory]
    [InlineData("zqx@exemplo_zqx.invalid")]
    [InlineData("zqx")]
    public void MentionThatTouchesAnAddressKeepsItsMarkerAndTheMapTakesTheWholeAddress(string original)
    {
        var held = new RerunSource("zqx@exemplo_zqx.invalid liga (00) 90000-0000", [new ItemOccurrence(0, 3, "PERSON", OccurrenceDestination.Pseudonymize)], "texto antigo zqx", null)
        {
            ItemId = 1,
            Map = [Entry(Mentioned, original)],
        };

        var produced = Assert.IsType<Resanitized>(DecidedItemTexts.Rerun(Steps(), CompositionRoot.SwapOf(), held));

        Assert.Equal($"{Mentioned} liga [contato]", produced.Pseudonymized);
        Assert.Equal([$"{Mentioned}:zqx@exemplo_zqx.invalid:False"], Entries(produced));
    }

    // The steps change the date glued to the address, so that the clean text does not show the address the map holds as the raw one does.
    [Fact]
    public void AddressTheStepsChangeKeepsTheMarkerOfItsRawText()
    {
        const string address = "zqx@exemplo_zqx.invalid7mar2024";
        var held = new RerunSource(address + " liga", [new ItemOccurrence(0, 3, "PERSON", OccurrenceDestination.Pseudonymize)], "texto antigo zqx", null)
        {
            ItemId = 1,
            Map = [Entry(Mentioned, address)],
        };

        var produced = Assert.IsType<Resanitized>(DecidedItemTexts.Rerun(Steps(), CompositionRoot.SwapOf(), held));

        Assert.Equal($"{Mentioned} liga", produced.Pseudonymized);
        Assert.Equal([$"{Mentioned}:zqx@exemplo_zqx.invalid[data]:False"], Entries(produced));
    }

    /// <summary>The rerun of the item of <see cref="Raw"/>, stored with an older sanitized text, pseudonymized before with the map given.</summary>
    private static Resanitized Rerun(params NewMapEntry[] map)
    {
        var held = new RerunSource(Raw, [Person(0)], "texto antigo zqx", null) { ItemId = 1, Map = map };
        return Assert.IsType<Resanitized>(DecidedItemTexts.Rerun(Steps(), CompositionRoot.SwapOf(), held));
    }

    private static SanitizationRerun Steps() => new(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()));

    private static ItemOccurrence Person(int start) => new(start, start + Original.Length, "PERSON", OccurrenceDestination.Pseudonymize);

    private static NewMapEntry Entry(string marker, string original, bool author = false) => new(marker, original, author, OccurrenceDestination.Pseudonymize);

    private static string[] Entries(Resanitized produced) => [.. produced.Map!.Select(entry => $"{entry.Marker}:{entry.Original}:{entry.Author}").Order(StringComparer.Ordinal)];
}
