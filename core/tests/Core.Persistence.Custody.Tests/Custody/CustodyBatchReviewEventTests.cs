using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The events of the review of a batch and of the treatment of its items (#1308): the draw of the sample and the review are the person's, the review tells by its reason whether
/// personal data was found, and each refuses the number that is no person before the one that is no batch; the treatment refuses a missing author and a batch that is no number.
/// </summary>
public sealed class CustodyBatchReviewEventTests
{
    private const string Version = "49ca4d5854062508ba965bbec6169a7898d926b3570c4deae45250f5a36d8700";

    private static readonly CustodyAuthor Person = CustodyAuthor.Person(7);

    [Fact]
    public void TheDrawOfTheSampleIsThePersonsAboutThatBatchForAnAdministrativeActWithNoReference()
    {
        var sampled = CustodyEvent.BatchSampled(7, 12);

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.IngestionBatch, 12), CustodyStep.BatchSampled, CustodyReason.AdministrativeAct, null),
            (sampled.Author, sampled.Item, sampled.Step, sampled.Reason, sampled.Reference));
    }

    [Theory]
    [InlineData(true, CustodyReason.ReviewFound)]
    [InlineData(false, CustodyReason.ReviewClean)]
    public void TheReviewIsThePersonsAboutThatBatchWithTheReasonOfWhatItFound(bool found, CustodyReason reason)
    {
        var reviewed = CustodyEvent.BatchReviewed(7, 12, found);

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.IngestionBatch, 12), CustodyStep.BatchReviewed, reason, null),
            (reviewed.Author, reviewed.Item, reviewed.Step, reviewed.Reason, reviewed.Reference));
    }

    [Fact]
    public void EachEventOfTheReviewRefusesTheNumberThatIsNoPersonBeforeTheBatch()
    {
        ArgumentOutOfRangeException[] refused =
        [
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchSampled(0, 0)),
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchReviewed(0, 0, found: false)),
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchReviewRefused(0, 0)),
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchReviewWithheld(0, 0)),
        ];

        Assert.All(refused, refusal => Assert.Equal("personId", refusal.ParamName));
    }

    [Fact]
    public void EachEventOfTheReviewRefusesABatchThatIsNoNumber()
    {
        ArgumentOutOfRangeException[] refused =
        [
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchSampled(7, 0)),
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchReviewed(7, 0, found: true)),
        ];

        Assert.All(refused, refusal => Assert.Equal("batchId", refusal.ParamName));
    }

    [Fact]
    public void TheTreatmentOfTheItemsWithoutAnAuthorIsRefusedByTheAuthorParameter()
    {
        ArgumentNullException[] refused =
        [
            Assert.Throws<ArgumentNullException>(() => CustodyEvent.BatchSanitized(null!, 5, Version)),
            Assert.Throws<ArgumentNullException>(() => CustodyEvent.BatchPseudonymized(null!, 5)),
        ];

        Assert.All(refused, refusal => Assert.Equal("author", refusal.ParamName));
    }

    [Fact]
    public void TheTreatmentOfABatchThatIsNoNumberIsRefusedByTheBatchParameter()
    {
        ArgumentOutOfRangeException[] refused =
        [
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchSanitized(Person, 0, Version)),
            Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.BatchPseudonymized(Person, 0)),
        ];

        Assert.All(refused, refusal => Assert.Equal("batchId", refusal.ParamName));
    }

    [Fact]
    public void TheSanitizationWithAVersionThatIsNotAFingerprintSaysWhatOneIs() =>
        Assert.Contains("64 lowercase hexadecimal", Assert.Throws<ArgumentException>(() => CustodyEvent.BatchSanitized(Person, 5, "destinations@1")).Message, StringComparison.Ordinal);

    [Fact]
    public void TheRejectionWithAMotiveThatIsNotANameSaysWhatOneIs() =>
        Assert.Contains("up to 63 characters", Assert.Throws<ArgumentException>(() => CustodyEvent.BatchRejected(Person, 1, "has space")).Message, StringComparison.Ordinal);
}
