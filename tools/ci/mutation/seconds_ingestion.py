"""The time the mutants of ``Core.Persistence.Ingestion`` took, from the logs of run
51413486279: the table `measured_cost` reads."""

from __future__ import annotations

INGESTION: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Persistence/Ingestion/BatchApprovals.cs": {
        "Task<BatchReviewOutcome?> RefusalAsync(": 44,
        "Task<BatchReviewResult> ApproveAsync(": 20,
        "Task<CustodyResult?> ApproveInAsync(": 16,
        "Task<BatchReviewOutcome?> CloseAsync(": 15,
    },
    "Core.Persistence/Ingestion/BatchClosing.cs": {
        "ContentActor Actor": 38,
    },
    "Core.Persistence/Ingestion/BatchCounts.cs": {
        "Task<List<T>> RowsAsync<T>(": 21,
        "long Replica(": 21,
        "BatchCount Destined(": 19,
        "BatchDetailCounts Counted(": 14,
        "string[] DestinationCodes": 11,
    },
    "Core.Persistence/Ingestion/BatchInsertion.cs": {
        "NpgsqlParameter Nullable(": 46,
    },
    "Core.Persistence/Ingestion/BatchOpening.cs": {
        "public BatchOpening(int domainId, long authorId, string? condition,": 24,
    },
    "Core.Persistence/Ingestion/BatchRegister.cs": {
        "Task<IReadOnlyList<BatchEntry>> ListAsync(": 12,
        "Task<IReadOnlyList<BatchEntry>> ListInAsync(": 11,
    },
    "Core.Persistence/Ingestion/BatchResult.cs": {
        "bool Collided": 89,
    },
    "Core.Persistence/Ingestion/BatchReviewResult.cs": {
        "bool Collided": 79,
    },
    "Core.Persistence/Ingestion/BatchReviews.cs": {
        "Task<BatchReviewResult> DrawAsync(": 196,
        "Task<CustodyResult?> DrawInAsync(": 170,
        "Task<BatchReviewResult> ReviewAsync(": 160,
        "BatchReviewOutcome? Refusal(": 143,
        "long[] Drawn(": 105,
        "Task<CustodyResult> AppendAsync(": 86,
        "BatchReviewResult Answered(": 83,
        "Task<int> RecordAsync(": 55,
        "Task<CustodyResult?> ReviewInAsync(": 53,
        "Task<BatchReviewOutcome?> DrawRefusalAsync(": 47,
        "int PlaceOf(": 46,
        "Task<BatchReviewResult> ReviewingAsync(": 39,
    },
    "Core.Persistence/Ingestion/BatchStateChange.cs": {
        "record BatchStateChange(": 123,
        "Task RemoveAsync(CustodyScope scope, C": 16,
    },
    "Core.Persistence/Ingestion/IngestionBatches.Pseudonymized.cs": {
        "Task<bool> PseudonymizedAsync(": 50,
        "Task<CustodyResult?> AppendPseudonymizedAsync(": 35,
        "class IngestionBatches": 19,
    },
    "Core.Persistence/Ingestion/IngestionBatches.cs": {
        "Task<BatchOutcome?> RefusedBeforeTheRowAsync(": 175,
        "Task<CustodyResult?> OpenInAsync(": 103,
        "BatchResult Answered(": 90,
        "Task<BatchResult> CloseOnceAsync(": 60,
        "Task<CustodyResult?> CloseInAsync(": 40,
    },
    "Core.Persistence/Ingestion/ItemListing.cs": {
        "Bound[] ValuesOf(": 98,
        "Task<CollectionPage> CountedPageAsync(": 76,
        "Task<CollectionPage> CountedReadingAsync(": 63,
        "CollectionAnnotation AnnotationOf(": 59,
        "CollectionCondition ConditionOf(": 32,
        "Task<bool> IsCuratedAsync(": 19,
        "string CodeOf(CollectionA": 19,
        "CollectionEntry EntryOf(": 19,
        "public ItemListing(": 14,
    },
    "Core.Persistence/Ingestion/ProgressCounts.cs": {
        "Task<ProgressRead> ReadingAsync(": 66,
        "Task<Published> KeepAsync(": 23,
        "Task<ProgressRead> ReadAsync(": 16,
        "long>>> ConditionsAsync(": 14,
        "long>> CountsAsync(": 12,
    },
    "Core.Persistence/Ingestion/ReviewStatements.cs": {
        "Task<long[]> NumbersAsync(": 93,
        "Task<BatchReview?> HeldAsync(": 76,
        "DateTimeOffset? Moment(": 57,
        "Task<BatchOutcome?> AcceptanceRefusalAsync(": 37,
        "BatchReview Row(": 23,
        "Task<int> ChangeAsync(": 21,
        "Task<BatchReviewOutcome?> ItemWithheldOutcomeAsync(": 12,
    },
    "Core.Persistence/Ingestion/SampleMarks.cs": {
        "Task<BatchReviewResult> MarkAsync(": 127,
        "Task<BatchReviewResult> MarkingAsync(": 85,
    },
    "Core.Persistence/Ingestion/SampleRefusals.cs": {
        "Task<CustodyResult?> RefuseInAsync(": 39,
        "Task<BatchReviewOutcome?> EarlyAsync(": 35,
        "void Guard(": 25,
        "Task<CustodyResult> AppendAsync(": 14,
        "Task<BatchReviewResult> StartAsync(": 12,
        "Task<BatchReviewOutcome?> BarringAsync(": 11,
    },
    "Core.Persistence/Ingestion/SampleTextReader.cs": {
        "Task<ContentReadResult> ReadAsync(": 33,
        "Task<CustodyResult?> ReadInAsync(": 11,
    },
    "Core.Persistence/Ingestion/SampleTextStatements.cs": {
        "NpgsqlCommand Command(": 12,
    },
}
