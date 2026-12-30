"""The time the mutants of ``Core.Persistence.Content`` took, from the logs of run
52151642296, without the share of the tests of the export, which run in the module of their own and
whose share is an estimate, not a timing: the table `measured_cost` reads. The members above 200 s are cut inside (0111): their time is shared
among the pieces by what each mutant took or, for one that did not run, by the tests that cover it;
the rest also has the time of a block that runs again when its mutants are all in pieces. What the
logs of runs 52200262878 and 52300076422 timed whole has the time they give; of the two mutants of
`Create`, the last has the time of the first."""

from __future__ import annotations

CONTENT: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Persistence/Content/AnnotationRow.cs": {
        "string Provenance": 42,
    },
    "Core.Persistence/Content/AnnotationSupport.cs": {
        "IReadOnlyList<AnnotationSupport> Of(": 102,
    },
    "Core.Persistence/Content/Annotations.cs": {
        "private static Bound[] Values(A": (104, 161, 167, 152, 74, 158, 162),
        "Task<AnnotationResult> OnceAsync(": (0, 97, 174),
        "public Annotations(": 196,
        "Task<bool> IsAssignedAsync(": 193,
        "Task<AnnotationResult> RecordAsync(": 100,
        "AnnotationOutcome? RefusalOf(": 31,
        "private static Bound[] Values(i": 22,
        "Task<object?> AskAsync(": 19,
        "Task<long?> WrittenAsync(": 17,
    },
    "Core.Persistence/Content/Arbitrating/DivergenceOpening.cs": {
        "AnnotationReading ReadingOf(": (97, 0, 172, 109, 0),
        "private static async Task<CustodyResult?> OpenAsync(": 183,
        "Task<List<AnnotationReading>> ReadingsAsync(": 69,
        "static class DivergenceOpening": 68,
    },
    "Core.Persistence/Content/Arbitrating/Divergences.cs": {
        "Task<WaitingDivergences> QueueAsync(": 110,
        "Bound[] Values(": 92,
        "Task<ResolutionResult> OnceAsync(": 87,
        "Task<bool> WrittenAsync(": 73,
        "public Divergences(": 46,
        "string CodeOf(": 21,
        "Task<T?> AsTheSystemAsync<T>(": 20,
        "Task<ResolutionResult> ResolveAsync(": 15,
    },
    "Core.Persistence/Content/Assigning/AssignmentRule.cs": {
        "static class AssignmentRule": 49,
    },
    "Core.Persistence/Content/Assigning/AssignmentWriting.cs": {
        "Task<CustodyResult> MakeAsync(": (27, 134, 93),
        "Task<CustodyResult> AfterItsEventAsync(": 132,
        "Task<CustodyResult?> RemoveAsync(": 20,
    },
    "Core.Persistence/Content/Assigning/Assignments.cs": {
        "public Assignments(": 105,
        "Task<MaterialProgressCounts?> MaterialProgressAsync(": 20,
    },
    "Core.Persistence/Content/Assigning/CampaignAssignments.cs": {
        "Task<CampaignResult> RedistributeAsync(": 55,
        "Task<AssignmentBoard?> BoardAsync(": 65,
        "Task<LabelLookup> LookUpAsync(": 34,
        "Bound[] Of(": 16,
        "public CampaignAssignments(": 15,
        "Task<CustodyResult?> RemoveEndedAsync(": 13,
        "Task<LabelHolder?> HolderAsync(": 11,
    },
    "Core.Persistence/Content/Assigning/Redistribution.cs": {
        "Task<Redistribution> DrawAsync(": 154,
        "Task<CustodyResult?> WriteAsync(": 12,
    },
    "Core.Persistence/Content/Assigning/WorkList.cs": {
        "public WorkList(": (117, 117, 0),
        "Task<WorkPage> PageAsync(": 35,
        "Task<WorkTotals> CountingAsync(": 21,
        "Bound[] ValuesOf(": 13,
        "AssignedItem ItemOf(": 10,
    },
    "Core.Persistence/Content/Campaigning/CampaignGround.cs": {
        "string ItemsDigest": 93,
    },
    "Core.Persistence/Content/Campaigning/CampaignOpening.cs": {
        "Bound[] Values(": (93, 0, 40, 96, 55, 109, 46, 93, 171, 43, 43),
        "Refused)> WriteAsync(": (0, 186, 179),
        "long[] PeopleOf(": 163,
        "string> CodesOf(": 143,
        "Task<CampaignGround> GroundAsync(": 113,
        "IReadOnlySet<long>>> ReadersAsync(": 113,
        "Bound FormOf(": 45,
        "Bound Domain": 41,
    },
    "Core.Persistence/Content/Campaigning/CampaignProgress.cs": {
        "sealed record CampaignProgress": 45,
    },
    "Core.Persistence/Content/Campaigning/CampaignRule.cs": {
        "IReadOnlyList<CampaignDefect> DefectsOf(": (56, 56, 47, 1, 49, 93, 168, 240, 134, 0),
        "Defect)> OfPeople(": (260, 0, 116, 23, 93, 210),
        "Defect)> OfMaterial(": (44, 0, 0, 140, 175),
        "bool IsPercent(": (196, 0, 96),
        "bool IsInterval(": (195, 0, 0, 139, 143, 0),
        "IReadOnlyList<string> Forms": 70,
    },
    "Core.Persistence/Content/Campaigning/CampaignWriting.cs": {
        "Task<CampaignResult> OnceAsync(": 196,
        "Task<CampaignResult> RunAsync(": 97,
        "internal CampaignWriting(": 31,
    },
    "Core.Persistence/Content/Campaigning/Campaigns.cs": {
        "Campaign CampaignOf(": (173, 60, 0, 80, 0, 89, 167),
        "Task<CampaignResult> OpenAsync(": (44, 147, 79, 0, 96, 109, 6, 0),
        "Task<CampaignProgress> ProgressAsync(": 192,
        "public Campaigns(": 177,
        "Task<Campaign?> LatestAsync(": 71,
        "Task<CampaignResult> CloseAsync(": 56,
        "Bound Annotation": 47,
        "CampaignResult? ChangedMeanwhile(": 12,
    },
    "Core.Persistence/Content/ContentActor.cs": {
        "ContentActor Person(": 123,
        "string NameOf(": 120,
        "ContentActor Of(": 86,
        "sealed record ContentActor": 52,
    },
    "Core.Persistence/Content/ContentColumns.cs": {
        "ProtectedColumn RawText": 119,
        "ProtectedColumn PseudonymizedText": 119,
        "IReadOnlyList<ClearColumn> Clear": 90,
        "ProtectedColumn SanitizedText": 80,
        "ProtectedColumn SanitizationTrail": 79,
        "ProtectedColumn ItemKey": 98,
        "string ItemText": 74,
        "string ReversalMap": 74,
        "ProtectedColumn Entries": 70,
        "ProtectedColumn Occurrences": 69,
    },
    "Core.Persistence/Content/ContentQueries.Annotation.cs": {
        "string ReadConversationReached": 45,
    },
    "Core.Persistence/Content/ContentTransaction.cs": {
        "internal static void Bind(": (87, 87, 160),
        "internal static Task<ContentTransaction> BeginAsync(": (28, 73, 145),
        "private ContentTransaction(": 88,
        "ValueTask DisposeAsync(": 88,
        "private static void Bind(": 84,
        "Task ChangeDomainAsync(": 72,
        "Task DeclareInScopeAsync(": 54,
    },
    "Core.Persistence/Content/Dating/DateShiftStatements.cs": {
        "Task<bool> InsertAsync(": 19,
        "Task<SealedShift?> ReadAsync(": 10,
    },
    "Core.Persistence/Content/Drafting/AnnotationDrafts.cs": {
        "Task<DraftOutcome> OnceAsync(": 51,
        "Bound[] Values(": 40,
        "public AnnotationDrafts(": 13,
        "Task<DraftOutcome> KeepAsync(": 13,
        "Bound[] TargetOf(": 11,
    },
    "Core.Persistence/Content/ItemSealing.cs": {
        "SealedContent Seal(": (0, 81, 176, 0, 0),
    },
    "Core.Persistence/Content/Measuring/MeasurementSurroundings.cs": {
        "sealed record MeasurementSurroundings": 27,
    },
    "Core.Persistence/Content/Measuring/Measurements.cs": {
        "Task<long> KeepAsync(": (11, 151, 76),
        "CampaignReading ReadingOf(": 149,
        "public Measurements(": 143,
        "Task<MeasurementResult> MeasureAsync(": 69,
        "Task<LastMeasurement?> LastAsync(": 68,
        "Measurement MeasurementOf(": 55,
        "Task<MeasurementSeries> SeriesAsync(": 44,
        "Task<MeasurementResult> OnceAsync(": 31,
        "Task<long?> GrantAsync(": 26,
        "Task<bool> IsOfTheReadingsAsync(": 23,
        "Bound Of(": 23,
        "Task<MeasurementSeries> OfCampaignAsync(": 22,
        "string[] LinesOf(": 19,
        "Task<CustodyResult?> AppendedAsync(": 18,
        "bool IsTooClose(": 16,
        "Task<IReadOnlyList<ToldCampaign>> ToldAsync(": 14,
        "Task<Material?> MaterialAsync(": 12,
    },
    "Core.Persistence/Content/OccurrenceJson.cs": {
        "JsonSerializerOptions Create(": (0, 0, 0, 147, 147),
        "string Write(": 71,
    },
    "Core.Persistence/Content/Opinions/ReadinessOpinions.cs": {
        "public ReadinessOpinions(": 132,
        "Task<OpinionOutcome> WithRetryAsync(": 94,
        "Recorded)> IssuedAsync(": 92,
        "Task<OpinionReading> LatestAsync(": 71,
        "Task<OpinionOutcome> IssueAsync(": 31,
        "EveryoneTwice)?> LastCampaignAsync(": 20,
        "Bound Of(": 26,
        "Task<List<StandingItem>> ItemsAsync(": 18,
        "Task<CustodyResult?> AppendedAsync(": 10,
    },
    "Core.Persistence/Content/ReplicationStore.cs": {
        "Task WriteOccurrencesAsync(": 26,
        "Task RecordingAsync(": 12,
        "Task WriteMarksAsync(": 12,
        "void Common(": 11,
    },
    "Core.Persistence/Content/TaxonomyVersions.cs": {
        "Task<bool> InsertAsync(": (136, 0, 0, 70, 114, 136, 131, 136, 90, 68),
        "Task<string?> RecordAsync(": (37, 136, 83, 136),
        "Task<string?> WriteAsync(": (6, 136, 142),
        "NpgsqlCommand OfVersion(": 143,
        "Task<List<string>> DefectsAsync(": 136,
        "HasDocument)?> WrittenAsync(": 125,
        "Task<List<PreviousTaxonomyVersion>> BeforeAsync(": 72,
        "Task<string?> OfCampaignAsync(": 40,
        "public TaxonomyVersions(": 27,
    },
}
