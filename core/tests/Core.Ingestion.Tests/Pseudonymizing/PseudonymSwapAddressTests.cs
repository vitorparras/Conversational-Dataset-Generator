using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// An occurrence that touches an electronic address is swapped with the whole address, under one marker, so that no piece of it stays in the text without its at sign (issue 1683);
/// a mention, which has nothing before the at sign, and a name out of an address are swapped as they are.
/// </summary>
public sealed class PseudonymSwapAddressTests
{
    private const string Address = "zqx@exemplo_zqx.invalid";

    private static readonly TextBoundaries Boundaries = new();

    [Theory]
    [InlineData(0, 3)]
    [InlineData(0, 11)]
    [InlineData(4, 11)]
    [InlineData(2, 6)]
    [InlineData(16, 23)]
    [InlineData(0, 23)]
    public void OccurrenceThatTouchesAnAddressTakesTheWholeAddress(int start, int end)
    {
        const string Before = "😀 fala em ";

        var swapped = Swapped($"{Before}{Address} hoje", Person(10 + start, 10 + end, 1));

        Assert.Equal($"{Before}PESSOA_00000011 hoje", swapped.Text);
        Assert.Equal([("PESSOA_00000011", Address)], swapped.Entries.Select(entry => (entry.Marker.Text, entry.Original)));
    }

    /// <summary>The spans the recognizer in use gave these texts, fixed here so that the test does not depend on the model.</summary>
    [Theory]
    [InlineData("zqx@beta.rc1-x deu erro no ensaio", 0, 9, "PERSON", "PESSOA_00000011 deu erro no ensaio", "zqx@beta.rc1-x")]
    [InlineData("zqx@exemplo.invalid2-zqx deu erro no ensaio", 0, 12, "PERSON", "PESSOA_00000011 deu erro no ensaio", "zqx@exemplo.invalid2-zqx")]
    [InlineData("manda zqx@exemplo.invalid2-zqx ok no ensaio", 6, 18, "PERSON", "manda PESSOA_00000011 ok no ensaio", "zqx@exemplo.invalid2-zqx")]
    [InlineData("zqx@exemplo.invalid98765-4321kg deu erro no ensaio", 12, 29, "ORGANIZATION", "ORGANIZACAO_00000011 deu erro no ensaio", "zqx@exemplo.invalid98765-4321kg")]
    [InlineData("manda zqx@exemplo.invalid98765-4321kg ok no ensaio", 18, 35, "ORGANIZATION", "manda ORGANIZACAO_00000011 ok no ensaio", "zqx@exemplo.invalid98765-4321kg")]
    [InlineData("manda zqx@exemplo.invalid2x ok no ensaio", 6, 27, "PERSON", "manda PESSOA_00000011 ok no ensaio", "zqx@exemplo.invalid2x")]
    public void AddressTheRecognizerCutIsTakenWhole(string text, int start, int end, string kind, string expected, string address)
    {
        var swapped = Swapped(text, Found(start, end, kind, 1));

        Assert.Equal(expected, swapped.Text);
        Assert.Equal([address], swapped.Entries.Select(entry => entry.Original));
    }

    [Fact]
    public void AddressThatIsTheWholeTextIsTakenWhole()
    {
        var swapped = Swapped(Address, Person(4, 11, 1));

        Assert.Equal(("PESSOA_00000011", Address), (swapped.Text, swapped.Entries.Single().Original));
    }

    [Fact]
    public void TwoOccurrencesInOneAddressTakeOneMarkerOfTheFirst()
    {
        var swapped = Swapped($"oi {Address}", Person(19, 26, 2), Person(3, 6, 1));

        Assert.Equal("oi PESSOA_00000011", swapped.Text);
        Assert.Equal([(Referent.Group(1), Address)], swapped.Entries.Select(entry => (entry.Referent, entry.Original)));
    }

    [Fact]
    public void OccurrencesOfTwoKindsInOneAddressTakeOneMarkerOfTheKindOfTheFirst()
    {
        const string Cut = "zqx@exemplo.invalid98765-4321kg";

        var swapped = Swapped($"{Cut} fim", Found(12, 29, OccurrenceKinds.Organization, 2), Person(0, 12, 1));

        Assert.Equal("PESSOA_00000011 fim", swapped.Text);
        Assert.Equal([(Referent.Group(1), Cut)], swapped.Entries.Select(entry => (entry.Referent, entry.Original)));
    }

    [Fact]
    public void AddressWithADateGluedIsTakenWholeInTheTextTheStepsLeft()
    {
        // The occurrence is read before the steps: the two dates change the text before it and beside it.
        const string Raw = "12/03/2024 zqx@exemplo.invalid7mar2024 fim";
        var steps = new SanitizationSteps([new IdentifierStep(Boundaries), new WrittenDateStep(Boundaries), new DestinationsStep()]);
        var clean = new Sanitizer(steps, Boundaries).Sanitize(Raw, [Person(11, 23, 1).Decided]).Sanitized!;

        var swapped = Swapped(clean.Text, new ReferredOccurrence(clean.Pseudonyms.Single(), Referent.Group(1)));

        Assert.Equal("[data] zqx@exemplo.invalid[data] fim", clean.Text);
        Assert.Equal("[data] PESSOA_00000011 fim", swapped.Text);
    }

    [Fact]
    public void NameBesideTheAddressKeepsItsOwnMarker()
    {
        var swapped = Swapped($"ZQXA {Address} ZQXA", Person(0, 4, 1), Person(9, 16, 2), Person(29, 33, 1));

        Assert.Equal("PESSOA_00000011 PESSOA_00000022 PESSOA_00000011", swapped.Text);
    }

    [Fact]
    public void MentionAndNameOfOnePersonShareTheMarkerAndLeaveTheAtSign()
    {
        var swapped = Swapped("@zqxa viu zqxa", Person(1, 5, 1), Person(10, 14, 1));

        Assert.Equal("@PESSOA_00000011 viu PESSOA_00000011", swapped.Text);
        Assert.Equal(["zqxa"], swapped.Entries.Select(entry => entry.Original));
    }

    private static Pseudonymized Swapped(string text, params ReferredOccurrence[] occurrences) =>
        new PseudonymSwap(Boundaries, (inUseElsewhere, known) => new ConversationMarkers(Draws.Of(11, 22), inUseElsewhere, known))
            .Swap(new SwapRequest { Sanitized = text, Occurrences = occurrences }, _ => false);

    private static ReferredOccurrence Person(int start, int end, int group) => Found(start, end, OccurrenceKinds.Person, group);

    private static ReferredOccurrence Found(int start, int end, string kind, int group) =>
        new(new DecidedOccurrence(new Occurrence(start, end, kind, "PROPN", "obj"), Destination.Pseudonymize), Referent.Group(group));
}
