"""How long the mutants of the dearest members of a file took to test, for an area whose parts the
number of tokens does not balance: Stryker runs for each mutant the tests that reach it, and nothing
in the text says how many those are."""

from __future__ import annotations

from .mutation_cost import Cost

#: The seconds one token weighs: what the members of the table are divided by, so that they and
#: the members weighed by their tokens add up in the same unit.
TOKEN_SECONDS = 0.6
#: The most seconds a member the table leaves out weighs, in a file of the table: every member that
#: took 30 s or more is there, and by tokens some of the others weighed eight times their time.
UNLISTED = 10
#: The seconds the mutants of a member take on the median machine, those of the `ConfigureAwait`
#: argument aside, worked out from the logs and reports of run 51320623106 and of its control: by
#: the project and path of its file and by a stretch of its declaration that no other member of the
#: file holds, with every run of blanks as one space. A member cut inside (`mutation_inside`) has
#: the seconds of the rest of it and then those of each piece. When a member changes its
#: declaration, or its number of pieces, the test of the table fails until its entry is mended.
MEASURED: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Persistence/Content/AnnotationSupport.cs": {
        "IReadOnlyList<AnnotationSupport> Of(": 101,
    },
    "Core.Persistence/Content/Annotations.cs": {
        "Bound[] Values(AnnotationRow": (128, 156, 152, 152, 162, 172, 172),
        "Task<AnnotationResult> OnceAsync(": 406,
        "Task<bool> IsAssignedAsync(": 339,
        "public Annotations(": 113,
        "Task<AnnotationResult> RecordAsync(": 101,
        "private static Bound[] Values(i": 61,
    },
    "Core.Persistence/Content/Arbitrating/DivergenceOpening.cs": {
        "AnnotationReading ReadingOf(": 397,
        "private static async Task<CustodyResult?> OpenAsync(": 182,
        "class DivergenceOpening": 110,
        "Task<List<AnnotationReading>> ReadingsAsync(": 65,
    },
    "Core.Persistence/Content/Arbitrating/Divergences.cs": {
        "Bound[] Values(": 85,
        "Task<ResolutionResult> OnceAsync(": 83,
        "Task<bool> WrittenAsync(": 60,
        "Task<WaitingDivergences> QueueAsync(": 57,
        "Task<ResolutionResult> ResolveAsync(": 42,
        "public Divergences(": 34,
    },
    "Core.Persistence/Content/Assigning/AssignmentRule.cs": {
        "class AssignmentRule": 46,
    },
    "Core.Persistence/Content/Assigning/AssignmentWriting.cs": {
        "Task<CustodyResult> MakeAsync(": 344,
        "Task<CustodyResult> AfterItsEventAsync(": 59,
        "Task<CustodyResult?> RemoveAsync(": 43,
    },
    "Core.Persistence/Content/Assigning/Assignments.cs": {
        "public Assignments(": 93,
    },
    "Core.Persistence/Content/Assigning/CampaignAssignments.cs": {
        "Task<CampaignResult> RedistributeAsync(": 79,
        "Task<AssignmentBoard?> BoardAsync(": 36,
        "public CampaignAssignments(": 35,
    },
    "Core.Persistence/Content/Assigning/Redistribution.cs": {
        "Task<Redistribution> DrawAsync(": 138,
    },
    "Core.Persistence/Content/Assigning/WorkList.cs": {
        "public WorkList(": 193,
        "Task<WorkPage> PageAsync(": 136,
    },
    "Core.Persistence/Content/Campaigning/CampaignGround.cs": {
        "string ItemsDigest": 55,
    },
    "Core.Persistence/Content/Campaigning/CampaignOpening.cs": {
        "Bound[] Values(": (73, 56, 165, 168, 308, 100),
        "Refused)> WriteAsync(": 403,
        "Task<CampaignGround> GroundAsync(": 267,
        "string> CodesOf(": 232,
        "long[] PeopleOf(": 201,
        "IReadOnlySet<long>>> ReadersAsync(": 149,
        "Bound Domain": 84,
        "Bound FormOf(": 59,
    },
    "Core.Persistence/Content/Campaigning/CampaignProgress.cs": {
        "record CampaignProgress(": 134,
    },
    "Core.Persistence/Content/Campaigning/CampaignRule.cs": {
        "IReadOnlyList<CampaignDefect> DefectsOf(": (53, 140, 49, 99, 336, 284, 104),
        "Defect)> OfPeople(": (321, 0, 116, 45, 93, 230),
        "Defect)> OfMaterial(": (66, 0, 197, 262),
        "bool IsPercent(": 427,
        "bool IsInterval(": 339,
        "IReadOnlyList<string> Forms": 229,
    },
    "Core.Persistence/Content/Campaigning/CampaignWriting.cs": {
        "Task<CampaignResult> OnceAsync(": 270,
        "Task<CampaignResult> RunAsync(": 91,
        "internal CampaignWriting(": 37,
    },
    "Core.Persistence/Content/Campaigning/Campaigns.cs": {
        "Campaign CampaignOf(": (47, 91, 137, 274),
        "Task<CampaignResult> OpenAsync(": (116, 181, 179, 2),
        "Task<CampaignProgress> ProgressAsync(": 195,
        "public Campaigns(": 172,
        "Task<Campaign?> LatestAsync(": 101,
        "Task<CampaignResult> CloseAsync(": 64,
        "Bound Annotation": 60,
    },
    "Core.Persistence/Content/ContentActor.cs": {
        "string NameOf(": 227,
        "ContentActor Person(": 221,
        "record ContentActor": 124,
        "ContentActor Of(": 123,
    },
    "Core.Persistence/Content/ContentColumns.cs": {
        "ProtectedColumn ItemKey": 128,
        "public static ProtectedColumn SanitizedText": 125,
        "ProtectedColumn SanitizationTrail": 116,
        "public static string ItemText": 107,
        "ProtectedColumn MapKey": 106,
        "public static ProtectedColumn PseudonymizedText": 104,
        "public static ProtectedColumn Occurrences": 97,
        "string ReversalMap": 91,
        "public static ProtectedColumn RawText": 68,
        "ProtectedColumn Entries": 66,
        "IReadOnlyList<ClearColumn> Clear": 50,
    },
    "Core.Persistence/Content/ContentTransaction.cs": {
        "internal static Task<ContentTransaction> BeginAsync(": 330,
        "internal static void Bind(": 322,
        "ValueTask DisposeAsync(": 268,
        "Task ChangeDomainAsync(": 178,
        "private static void Bind(": 166,
        "private ContentTransaction(": 118,
        "Task DeclareInScopeAsync(": 60,
    },
    "Core.Persistence/Content/Dating/DateShiftStatements.cs": {
        "Task InsertAsync(": 57,
    },
    "Core.Persistence/Content/Drafting/AnnotationDrafts.cs": {
        "Bound[] Values(": 123,
        "Task<DraftOutcome> OnceAsync(": 91,
    },
    "Core.Persistence/Content/ItemAccommodation.cs": {
        "bool IsCode(": 58,
        "bool IsLowercase(": 58,
        "bool IsCodeCharacter(": 54,
        "public ItemAccommodation(": 47,
    },
    "Core.Persistence/Content/ItemOccurrence.cs": {
        "record ItemOccurrence": 32,
    },
    "Core.Persistence/Content/ItemSealing.cs": {
        "SealedContent Seal(": 234,
    },
    "Core.Persistence/Content/Measuring/Measurements.cs": {
        "Task<long> KeepAsync(": 164,
        "CampaignReading ReadingOf(": 99,
        "public Measurements(": 92,
        "Task<LastMeasurement?> LastAsync(": 67,
        "Task<MeasurementResult> MeasureAsync(": 41,
        "Task<MeasurementSeries> SeriesAsync(": 39,
        "string[] LinesOf(": 33,
        "Task<long?> GrantAsync(": 32,
    },
    "Core.Persistence/Content/OccurrenceJson.cs": {
        "JsonSerializerOptions Create(": 273,
        "string Write(": 91,
    },
    "Core.Persistence/Content/Opinions/ReadinessOpinions.cs": {
        "Task<OpinionOutcome> WithRetryAsync(": 115,
        "public ReadinessOpinions(": 104,
        "Recorded)> IssuedAsync(": 75,
    },
    "Core.Persistence/Content/ReplicationStore.cs": {
        "Task WriteOccurrencesAsync(": 55,
    },
    "Core.Persistence/Content/TaxonomyVersions.cs": {
        "Task<bool> InsertAsync(": (66, 0, 134, 201, 201, 201),
        "Task<string?> RecordAsync(": (1, 227, 190, 95),
        "Task<string?> WriteAsync(": 414,
        "HasCategoryDigests)?> WrittenAsync(": 169,
        "NpgsqlCommand OfVersion(": 150,
        "Task<List<string>> DefectsAsync(": 114,
        "Task<string?> OfCampaignAsync(": 89,
        "Task<List<PreviousTaxonomyVersion>> BeforeAsync(": 67,
        "public TaxonomyVersions(": 65,
    },
}


def measured(text: str, cut: tuple[tuple[int, int, int], ...], file: str) -> list[list[int]]:
    """The weights of the slices ``cut`` of ``file``, whose text is ``text``: the time of the table
    for a member in it, one for each of its pieces when it has them; at most ``UNLISTED`` for
    another of the same file; and what the slice already weighed when the table lacks the file."""
    known = MEASURED.get(file)
    if known is None:
        return [[cost] for _, _, cost in cut]
    raw = text.encode("utf-16-le")
    held = (" ".join(raw[2 * a : 2 * b].decode("utf-16-le").split()) for a, b, _ in cut)
    return [
        next((timed(cost, known[key]) for key in known if key in stretch), [unlisted(cost)])
        for stretch, (_, _, cost) in zip(held, cut, strict=True)
    ]


def timed(cost: int, seconds: int | tuple[int, ...]) -> list[int]:
    """``cost`` with the weight of ``seconds``, or of each of them; what Stryker does with the slice
    stays."""
    every = (seconds,) if isinstance(seconds, int) else seconds
    return [like(cost, max(1, round(each / TOKEN_SECONDS))) for each in every]


def unlisted(cost: int) -> int:
    """What a member the table leaves out weighs: its tokens, up to ``UNLISTED``; one of the suite
    is not bounded, since its mutants run every test."""
    if isinstance(cost, Cost) and cost.suite:
        return cost
    return like(cost, min(cost, round(UNLISTED / TOKEN_SECONDS)))


def like(cost: int, weight: int) -> int:
    """``weight`` with what Stryker does with the slice of ``cost``."""
    if not isinstance(cost, Cost):
        return weight
    return Cost(weight, cost.suite, cost.inert, cost.once)
