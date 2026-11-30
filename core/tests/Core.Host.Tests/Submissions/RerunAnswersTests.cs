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
/// with no pair refuses the item with the reason, and a service that does not answer leaves it unanswered.
/// </summary>
public sealed class RerunAnswersTests
{
    private const string Place = "ZQXCIDADE";
    private const string Raw = Place + " fica longe";
    private const string Other = "outro texto zqx";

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

        _ = await AnswerAsync(recognizer, Old(OccurrenceDestination.Pseudonymize) with { Batch = [Other, Raw], Position = 1 });

        var asked = Assert.Single(recognizer.AskedItems);
        Assert.Equal([new ItemText(Other, null), new ItemText(Raw, null)], asked.Texts);
        Assert.Equal((SubmissionAnalysis.Language, ContractVersion.Current), (asked.Language, asked.ContractVersion));
    }

    [Fact]
    public async Task OldItemTakesTheGroupsOfItsOwnTextInTheBatch()
    {
        var answered = ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse([new GroupedOccurrence(1, 0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj", 0)], [], "zqx-model-0102"));

        var answer = await RerunAnswers.OfAsync(
            Work(), () => new GroupsRecognizer(answered), Old(OccurrenceDestination.Pseudonymize) with { Batch = [Other, Raw], Position = 1 }, TestContext.Current.CancellationToken);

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
        var held = Old(OccurrenceDestination.Pseudonymize) with { Batch = null, Map = [new NewMapEntry("LUGAR_00000003", Place, false, OccurrenceDestination.Pseudonymize)] };

        var answer = await AnswerAsync(recognizer, held);

        Assert.Equal(("LUGAR_00000003 fica longe", 0), (answer.Produced?.Pseudonymized, recognizer.AskedItems.Count));
    }

    [Fact]
    public async Task ServiceIsAskedOnceForTheItemsOfABatch()
    {
        var recognizer = Answering(new Occurrence(0, Place.Length, OccurrenceKinds.Location, "PROPN", "nsubj"));
        var answers = new RerunAnswers();
        var first = Old(OccurrenceDestination.Pseudonymize) with { Batch = [Raw, Raw], Position = 0 };
        var second = first with { ItemId = 8, Position = 1 };

        var answered = new[] { await PreparedAsync(answers, recognizer, first), await PreparedAsync(answers, recognizer, second) };
        var otherBatch = await PreparedAsync(answers, recognizer, first with { Batch = [Raw, Other] });

        Assert.Equal(2, recognizer.AskedItems.Count);
        Assert.Equal([new ItemText(Raw, null), new ItemText(Other, null)], recognizer.AskedItems[1].Texts);
        Assert.All(answered.Append(otherBatch), answer => Assert.StartsWith("LUGAR_", answer.Produced?.Pseudonymized, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BatchTheServiceDidNotAnswerIsAskedAgain()
    {
        var recognizer = AnsweringRecognizer.Unavailable(UnavailabilityReason.TimedOut);
        var answers = new RerunAnswers();

        var answered = new[] { await PreparedAsync(answers, recognizer, Old(OccurrenceDestination.Preserve)), await PreparedAsync(answers, recognizer, Old(OccurrenceDestination.Preserve)) };

        Assert.Equal(2, recognizer.AskedItems.Count);
        Assert.All(answered, answer => Assert.Equal(RerunAnswer.Unanswered, answer));
    }

    [Fact]
    public async Task AnswersAreLetGoAfterAsManyBatchesAsRemembered()
    {
        var recognizer = Answering();
        var answers = new RerunAnswers();
        var batches = Enumerable.Range(0, RerunAnswers.Remembered + 1).Select(batch => Old(OccurrenceDestination.Preserve) with { Batch = [Raw, $"{Other} {batch}"] }).ToList();

        foreach (var batch in batches.Append(batches[0]).Append(batches[^1]))
        {
            _ = await PreparedAsync(answers, recognizer, batch);
        }

        // The batch after the last remembered lets the others go: the first is asked again, and the last, kept, is not.
        Assert.Equal(RerunAnswers.Remembered + 2, recognizer.AskedItems.Count);
    }

    private static async Task<RerunAnswer> PreparedAsync(RerunAnswers answers, AnsweringRecognizer recognizer, RerunSource held) =>
        (await answers.PreparedAsync(Work(), () => recognizer, held, TestContext.Current.CancellationToken))(held);

    /// <summary>An item of <see cref="Raw"/> stored with no map, its place held with the destination given, alone in its batch.</summary>
    private static RerunSource Old(OccurrenceDestination place) =>
        new(Raw, [new ItemOccurrence(0, Place.Length, OccurrenceKinds.Location, place)], "texto antigo zqx", null) { ItemId = 7, Batch = [Raw], Position = 0 };

    private static AnsweringRecognizer Answering(params Occurrence[] found) => new(RecognitionOutcome.Analyzed(new AnalysisResponse(found, "zqx-model-0102")));

    private static Task<RerunAnswer> AnswerAsync(AnsweringRecognizer recognizer, RerunSource held) =>
        RerunAnswers.OfAsync(Work(), () => recognizer, held, TestContext.Current.CancellationToken);

    private static (SanitizationRerun, Ingestion.Pseudonymizing.PseudonymSwap) Work() =>
        (new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())), CompositionRoot.SwapOf());

    /// <summary>A recognizer that answers every item with the groups given, as they are, wherever the texts are.</summary>
    private sealed class GroupsRecognizer(ItemRecognitionOutcome answered) : IRecognizer
    {
        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("Only the item is asked.");

        public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken) => Task.FromResult(answered);
    }
}
