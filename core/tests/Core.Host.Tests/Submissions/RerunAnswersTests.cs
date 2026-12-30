using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The first pseudonymized text of an item stored before the coreference (issue 102, F3): the service is asked once for the raw texts of its batch, with no author, and gives only the
/// groups; each occurrence held takes the group of its pair and keeps its destination, but for the place a slice before A preserved, which becomes a marker (0056). An occurrence held
/// with no pair refuses the item with the reason, and a service that does not answer leaves it unanswered. The text asked of the service carries the model of the answer, kept for
/// the batch, and the contract; one rerun without asking carries none.
/// </summary>
public sealed class RerunAnswersTests
{
    private const string Place = "ZQXCIDADE";
    private const string Raw = Place + " fica longe";
    private const string Other = "outro texto zqx";

    /// <summary>The first of the items whose raw text is <see cref="Other"/> followed by how far it is from it, for batches that differ in one item.</summary>
    private const long Others = 100;

    /// <summary>
    /// What opens the raw texts of the other items, as the reading of the rerun does: <see cref="Raw"/> for the items 7 and 8, <see cref="Other"/> and how far from <see cref="Others"/>
    /// for those from it, and <see cref="Other"/> for any other; no map and no occurrences, which the first pseudonymized text does not open.
    /// </summary>
    private static readonly BatchReading Texts = new(
        (_, _) => Task.FromResult<IReadOnlyList<NewMapEntry>?>(null),
        (item, _) => Task.FromResult<string?>(item switch
        {
            7 or 8 => Raw,
            >= Others => $"{Other} {item - Others}",
            _ => Other,
        }),
        (_, _) => Task.FromResult<IReadOnlyList<ItemOccurrence>?>(null));

    [Fact]
    public async Task PreservedPlaceOfAnOldItemBecomesAMarker()
    {
        var recognizer = Answering(new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj"));

        var answer = await AnswerAsync(recognizer, Old(OccurrenceDestination.Preserve));

        var produced = Assert.IsType<Resanitized>(answer.Produced);
        var marker = Assert.Single(produced.Map!).Marker;
        Assert.Equal((true, $"{marker} fica longe"), (marker.StartsWith("LUGAR_", StringComparison.Ordinal), produced.Pseudonymized));
        Assert.Equal([$"{marker}:{Place}:False:{OccurrenceDestination.Pseudonymize}"], produced.Map!.Select(entry => $"{entry.Marker}:{entry.Original}:{entry.Author}:{entry.Destination}"));
        Assert.Null(answer.Refusal);
    }

    [Theory]
    [InlineData("ORGANIZATION", OccurrenceDestination.Preserve, true)]
    [InlineData("PERSON", OccurrenceDestination.Preserve, true)]
    [InlineData("LOCATION", OccurrenceDestination.Remove, false)]
    public async Task EveryOtherDestinationOfAnOldItemIsKept(string kind, OccurrenceDestination destination, bool kept)
    {
        var held = Old(destination) with { Occurrences = [new ItemOccurrence(0, Place.Length, kind, destination)] };

        var answer = await AnswerAsync(Answering(new Occurrence(0, Place.Length, kind, "PROPN", "nsubj")), held);

        var produced = Assert.IsType<Resanitized>(answer.Produced);
        Assert.Equal((0, kept), (produced.Map!.Count, produced.Pseudonymized!.Contains(Place, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task OldItemIsAskedOnceWithTheTextsOfItsBatchAndNoAuthor()
    {
        var recognizer = Answering(new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj"));

        _ = await AnswerAsync(recognizer, Old(OccurrenceDestination.Pseudonymize) with { Layout = Layout(6, 7) });

        var asked = Assert.Single(recognizer.AskedItems);
        Assert.Equal([new ItemText(Other, null), new ItemText(Raw, null)], asked.Texts);
        Assert.Equal((SubmissionAnalysis.Language, ContractVersion.Current), (asked.Language, asked.ContractVersion));
    }

    [Fact]
    public async Task OldItemTakesTheGroupsOfItsOwnTextInTheBatch()
    {
        var answered = ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse([new GroupedOccurrence(1, 0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj", 0)], [], "zqx-model@0102"));

        var held = Old(OccurrenceDestination.Pseudonymize) with { Layout = Layout(6, 7) };
        var (steps, swap) = Work();
        var answer = (await new RerunAnswers(_ => Texts).PreparedAsync(steps, swap, () => new GroupsRecognizer(answered), held, TestContext.Current.CancellationToken))(held);

        Assert.StartsWith("LUGAR_", Assert.IsType<Resanitized>(answer.Produced).Pseudonymized, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 9, "LOCATION")]
    [InlineData(0, 8, "LOCATION")]
    [InlineData(0, 9, "PERSON")]
    public async Task OldItemWithAnOccurrenceWithoutPairIsRefusedWithTheReason(int start, int end, string kind)
    {
        var answer = await AnswerAsync(Answering(new Occurrence(start, end, kind, "PROPN", "nsubj")), Old(OccurrenceDestination.Preserve));

        Assert.Equal(new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair), answer);
    }

    [Fact]
    public async Task OldItemTheServiceDoesNotAnswerIsUnanswered()
    {
        var answer = await AnswerAsync(AnsweringRecognizer.Unavailable(UnavailabilityReason.TimedOut), Old(OccurrenceDestination.Preserve));

        Assert.Equal(RerunAnswer.Unanswered, answer);
    }

    [Fact]
    public async Task ItemThatHoldsAMapIsRerunWithoutAskingTheService()
    {
        var recognizer = Answering();
        var held = Old(OccurrenceDestination.Pseudonymize) with { Layout = null, Map = [new NewMapEntry("LUGAR_00000003", Place, false, OccurrenceDestination.Pseudonymize)] };

        var answer = await AnswerAsync(recognizer, held);

        Assert.Equal(("LUGAR_00000003 fica longe", 0), (answer.Produced?.Pseudonymized, recognizer.AskedItems.Count));
    }

    // The map of the message was written by steps that left the name as it came; the steps in force repair its letters, and the name, which the map holds by its raw text, is not new.
    [Fact]
    public async Task MessageWhoseNameTheStepsRepairKeepsItsMarkerWithoutAskingTheService()
    {
        const string misread = "ZqxbrÃ£o";
        var recognizer = Answering();
        var held = new RerunSource(misread + " liga (00) 90000-0000", [new ItemOccurrence(0, 8, OccurrenceKinds.Person, OccurrenceDestination.Pseudonymize)], "texto antigo zqx", null)
        {
            ItemId = 7,
            Layout = new RerunBatch(true, [new RerunBatchItem(7, false, 70)]),
            Map = [new NewMapEntry("PESSOA_00000009", misread, false, OccurrenceDestination.Pseudonymize)],
        };

        var answer = await AnswerAsync(recognizer, held);

        Assert.Equal(("PESSOA_00000009 liga [contato]", 0), (answer.Produced?.Pseudonymized, recognizer.AskedItems.Count));
    }

    // A map written before the swap took the address whole holds only the piece the mention covers, and the name is not new either.
    [Theory]
    [InlineData("zqx@exemplo_zqx.invalid")]
    [InlineData("zqx")]
    public async Task MessageWhoseNameTouchesAnAddressKeepsItsMarkerWithoutAskingTheService(string original)
    {
        var recognizer = Answering();
        var held = new RerunSource("zqx@exemplo_zqx.invalid liga (00) 90000-0000", [new ItemOccurrence(0, 3, OccurrenceKinds.Person, OccurrenceDestination.Pseudonymize)], "texto antigo zqx", null)
        {
            ItemId = 7,
            Layout = new RerunBatch(true, [new RerunBatchItem(7, false, 70)]),
            Map = [new NewMapEntry("PESSOA_00000009", original, false, OccurrenceDestination.Pseudonymize)],
        };

        var answer = await AnswerAsync(recognizer, held);

        Assert.Equal(("PESSOA_00000009 liga [contato]", 0), (answer.Produced?.Pseudonymized, recognizer.AskedItems.Count));
    }

    [Fact]
    public async Task ServiceIsAskedOnceForTheItemsOfABatch()
    {
        var recognizer = Answering(new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj"));
        var answers = new RerunAnswers(_ => Texts);
        var first = Old(OccurrenceDestination.Pseudonymize) with { Layout = Layout(7, 8) };
        var second = first with { ItemId = 8 };

        var answered = new[] { await PreparedAsync(answers, recognizer, first), await PreparedAsync(answers, recognizer, second) };
        var otherBatch = await PreparedAsync(answers, recognizer, first with { Layout = Layout(7, 9) });

        Assert.Equal(2, recognizer.AskedItems.Count);
        Assert.Equal([new ItemText(Raw, null), new ItemText(Other, null)], recognizer.AskedItems[1].Texts);
        Assert.All(answered.Append(otherBatch), answer => Assert.StartsWith("LUGAR_", answer.Produced?.Pseudonymized, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BatchTheServiceDidNotAnswerIsAskedAgain()
    {
        var recognizer = AnsweringRecognizer.Unavailable(UnavailabilityReason.TimedOut);
        var answers = new RerunAnswers(_ => Texts);

        var answered = new[] { await PreparedAsync(answers, recognizer, Old(OccurrenceDestination.Preserve)), await PreparedAsync(answers, recognizer, Old(OccurrenceDestination.Preserve)) };

        Assert.Equal(2, recognizer.AskedItems.Count);
        Assert.All(answered, answer => Assert.Equal(RerunAnswer.Unanswered, answer));
    }

    [Fact]
    public async Task AnswersAreLetGoAfterAsManyBatchesAsRemembered()
    {
        var recognizer = Answering();
        var answers = new RerunAnswers(_ => Texts);
        var batches = Enumerable.Range(0, RerunAnswers.Remembered + 1).Select(batch => Old(OccurrenceDestination.Preserve) with { Layout = Layout(7, Others + batch) }).ToList();

        foreach (var batch in batches.Append(batches[0]).Append(batches[^1]))
        {
            _ = await PreparedAsync(answers, recognizer, batch);
        }

        // The batch after the last remembered lets the others go: the first is asked again, and the last, kept, is not.
        Assert.Equal(RerunAnswers.Remembered + 2, recognizer.AskedItems.Count);
    }

    [Fact]
    public async Task ItemsOfABatchCarryTheModelOfTheOneAnswerAndTheContract()
    {
        var recognizer = Answering(new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj"));
        var answers = new RerunAnswers(_ => Texts);
        var first = Old(OccurrenceDestination.Pseudonymize) with { Layout = Layout(7, 8) };

        var answered = new[] { await PreparedAsync(answers, recognizer, first), await PreparedAsync(answers, recognizer, first with { ItemId = 8 }) };

        _ = Assert.Single(recognizer.AskedItems);
        Assert.All(answered, answer => Assert.Equal(("zqx-model@0102", ContractVersion.Current), (answer.Produced?.ModelVersion, answer.Produced?.ContractVersion)));
    }

    [Fact]
    public async Task ModelLongerThanTheColumnHoldsIsNotCarriedButTheContractIs()
    {
        var recognizer = new AnsweringRecognizer(RecognitionOutcome.Analyzed(new AnalysisResponse([new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj")], new string('z', 129))));

        var answer = await AnswerAsync(recognizer, Old(OccurrenceDestination.Pseudonymize));

        var produced = Assert.IsType<Resanitized>(answer.Produced);
        Assert.Equal(((string?)null, ContractVersion.Current), (produced.ModelVersion, produced.ContractVersion));
    }

    [Fact]
    public async Task ItemRerunWithoutAskingTheServiceCarriesNoVersion()
    {
        var recognizer = Answering();
        var held = Old(OccurrenceDestination.Pseudonymize) with { Layout = null, Map = [new NewMapEntry("LUGAR_00000003", Place, false, OccurrenceDestination.Pseudonymize)] };

        var answer = await AnswerAsync(recognizer, held);

        var produced = Assert.IsType<Resanitized>(answer.Produced);
        Assert.Equal(((string?)null, (string?)null, 0), (produced.ModelVersion, produced.ContractVersion, recognizer.AskedItems.Count));
    }

    private static async Task<RerunAnswer> PreparedAsync(RerunAnswers answers, AnsweringRecognizer recognizer, RerunSource held)
    {
        var (steps, swap) = Work();
        return (await answers.PreparedAsync(steps, swap, () => recognizer, held, TestContext.Current.CancellationToken))(held);
    }

    /// <summary>An item of <see cref="Raw"/> stored with no map, its place held with the destination given, alone in its batch.</summary>
    private static RerunSource Old(OccurrenceDestination place) =>
        new(Raw, [new ItemOccurrence(0, Place.Length, OccurrenceKinds.Location, place)], "texto antigo zqx", null) { ItemId = 7, Layout = Layout(7) };

    /// <summary>A batch of the items given, in their order, none emptied nor holding a map.</summary>
    private static RerunBatch Layout(params long[] items) => new(false, [.. items.Select(item => new RerunBatchItem(item, false, null))]);

    private static AnsweringRecognizer Answering(params Occurrence[] found) => new(RecognitionOutcome.Analyzed(new AnalysisResponse(found, "zqx-model@0102")));

    private static Task<RerunAnswer> AnswerAsync(AnsweringRecognizer recognizer, RerunSource held) => PreparedAsync(new RerunAnswers(_ => Texts), recognizer, held);

    private static (SanitizationRerun, Ingestion.Pseudonymizing.PseudonymSwap) Work() =>
        (new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())), CompositionRoot.SwapOf());

    /// <summary>A recognizer that answers every item with the groups given, as they are, wherever the texts are.</summary>
    private sealed class GroupsRecognizer(ItemRecognitionOutcome answered) : IRecognizer
    {
        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("Only the item is asked.");

        public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken) => Task.FromResult(answered);
    }
}
