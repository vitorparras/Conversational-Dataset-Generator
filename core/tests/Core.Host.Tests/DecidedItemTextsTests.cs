using Core.Boundary.Contracts;
using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Ingestion;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using SwapMarker = Core.Ingestion.Pseudonymizing.Marker;

namespace Core.Host.Tests;

/// <summary>
/// The texts of an item are built from the material the destinations were decided for, with the fake recognizer and the policy as they are:
/// what is stored is what was found, with the destination the policy chose and the offsets as they crossed the boundary (issue 84, CA-1).
/// </summary>
public sealed class DecidedItemTextsTests
{
    private const string Marker = "ZQX-FAKE-PERSON";
    private const string Text = "Falei com " + Marker + " ontem";

    [Fact]
    public async Task TheOccurrencesStoredAreTheOnesTheRecognizerFoundWithTheDestinationThePolicyChose()
    {
        var decided = await DecidedAsync(Text);

        var texts = DecidedItemTexts.Of(decided, 0, Text, Sanitized(decided, Text));

        Assert.Equal(Text, texts.Raw);
        var stored = Assert.Single(texts.Occurrences!);
        Assert.Equal((10, 10 + Marker.Length, "PERSON", OccurrenceDestination.Pseudonymize), (stored.Start, stored.End, stored.Kind, stored.Destination));
    }

    [Fact]
    public async Task ATextWithNothingFoundIsStoredAsDecidedWithNoOccurrence()
    {
        var plain = "ZQX-FAKE-NOTHING sem ninguem";
        var decided = await DecidedAsync(plain);

        var texts = DecidedItemTexts.Of(decided, 0, plain, Sanitized(decided, plain));

        Assert.Empty(texts.Occurrences!);
    }

    [Fact]
    public void AnItemWhoseDestinationsWereNeverDecidedIsNotRerun() =>
        Assert.Null(DecidedItemTexts.Rerun(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())), CompositionRoot.SwapOf(), new RerunSource(Text, null, Text, null)));

    [Fact]
    public async Task NoMaterialIsADefect()
    {
        var decided = await DecidedAsync(Text);
        var sanitized = Sanitized(decided, Text);

        var defect = Assert.Throws<ArgumentNullException>(() => DecidedItemTexts.Of(null!, 0, Text, sanitized));

        Assert.Equal("material", defect.ParamName);
    }

    [Fact]
    public async Task NoSanitizedTextIsADefect()
    {
        var decided = await DecidedAsync(Text);

        var defect = Assert.Throws<ArgumentNullException>(() => DecidedItemTexts.Of(decided, 0, Text, null!));

        Assert.Equal("clean", defect.ParamName);
    }

    // A new version of the list puts every item sanitized before it back in line to be rerun; the list in force is fixed here, so that a new one comes in on purpose.
    [Fact]
    public void TheListOfStepsInForceKeepsItsVersion() =>
        Assert.Equal("67a0ba865e2dc0ce1a5e70cdc404f4c8a5223f4c0c2dfc6ab7094c1dafc96cde", CompositionRoot.StepsOf().Version);

    [Fact]
    public async Task TheItemCarriesTheSanitizedTextWithTheVersionAndOneCountForEachDeclaredStep()
    {
        var decided = await DecidedAsync(Text);

        var sanitization = DecidedItemTexts.Of(decided, 0, Text, Sanitized(decided, Text)).Sanitization;

        Assert.NotNull(sanitization);
        Assert.Equal((Text, CompositionRoot.StepsOf().Version, "codificacao@1\nartefatos@1\nidentificadores@6\ndatas@3\ndestinos@2"), (sanitization.Text, sanitization.Version, sanitization.Steps));
        Assert.Equal([0, 0, 0, 0, 0], sanitization.Counts);
        Assert.Equal(Text.Length, TrailJson.Read(sanitization.Trail).RawLength);
    }

    // The first pseudonymized text of an item stored before the coreference: the mentions of one group share a marker, another group has another, and the draw is told which markers
    // another item holds.
    [Fact]
    public void FirstPseudonymizedGivesOneMarkerToEachGroupDrawnWithoutTheMarkersOthersHold()
    {
        const string raw = Marker + "-1 viu " + Marker + "-2 e " + Marker + "-3";
        Func<SwapMarker, bool>? inUse = null;
        var swap = new PseudonymSwap(new TextBoundaries(), (taken, known) =>
        {
            inUse = taken;
            return new ConversationMarkers(new MarkerDraw(), taken, known);
        });
        var held = new RerunSource(raw, null, raw, null) { ItemId = 1, Taken = new HashSet<string>(["PESSOA_00000042"], StringComparer.Ordinal) };
        var steps = new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()));

        var produced = Assert.IsType<Resanitized>(DecidedItemTexts.First(steps, swap, held, [Mention(raw, 0, 1), Mention(raw, 1, 2), Mention(raw, 2, 1)]));

        var first = produced.Pseudonymized![..15];
        var second = produced.Pseudonymized[(15 + "-1 viu ".Length)..][..15];
        Assert.Equal(($"{first}-1 viu {second}-2 e {first}-3", true, true), (produced.Pseudonymized, first.StartsWith("PESSOA_", StringComparison.Ordinal), first != second));
        Assert.Equal((true, false), (inUse!(new SwapMarker(MarkerKind.Person, 42)), inUse(new SwapMarker(MarkerKind.Person, 43))));
    }

    /// <summary>The mention of the person that is the nth in the text given, pseudonymized, with the group given.</summary>
    private static DecidedOccurrence Mention(string text, int nth, int group)
    {
        var start = -1;
        for (var found = 0; found <= nth; found++)
        {
            start = text.IndexOf(Marker, start + 1, StringComparison.Ordinal);
        }

        return new DecidedOccurrence(new Occurrence(start, start + Marker.Length, "PERSON", "", ""), Destination.Pseudonymize) { Group = group };
    }

    private static SanitizedText Sanitized(DecidedMaterial decided, string text) =>
        Assert.IsType<SanitizedText>(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()).Sanitize(text, decided.Of(0)).Sanitized);

    private static async Task<DecidedMaterial> DecidedAsync(string text)
    {
        var read = ReadOutcome.Read(new ReadMaterial([new ReadUnit(text, null, null, null, [])]));
        var material = Assert.IsAssignableFrom<Material>(new FormConference(new TextBoundaries()).Confer(MaterialForm.Document, read).Accepted);
        var request = new AnalysisRequest(text, "pt", "ZQX-REF-0001", ContractVersion.Current);
        var analysis = await new FakeRecognizer().RecognizeAsync(request, TestContext.Current.CancellationToken);

        return Assert.IsType<DecidedMaterial>(DecidedMaterial.Decide(material, [analysis]).Decided);
    }
}
