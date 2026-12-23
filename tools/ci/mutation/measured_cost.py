"""How long the mutants of the dearest members of a file took to test, for an area whose parts the
number of tokens does not balance: Stryker runs for each mutant the tests that reach it, and nothing
in the text says how many those are."""

from __future__ import annotations

from .mutation_cost import Cost

#: The seconds one token weighs: what the members of the table are divided by, so that they and
#: the members weighed by their tokens add up in the same unit.
TOKEN_SECONDS = 0.6
#: The seconds the mutants of a member take, those of the `ConfigureAwait` argument aside, worked
#: out from the logs and reports of run 51320623106: by the project and path of its file and by a
#: stretch of its declaration that no other member of the file holds, with every run of blanks as
#: one space. A member that changes its declaration weighs its tokens, and the
#: test of the table fails until its entry is mended.
MEASURED: dict[str, dict[str, int]] = {
    "Core.Persistence/Content/Annotations.cs": {
        "Bound[] Values(AnnotationRow": 269,
        "Task<AnnotationResult> OnceAsync(": 208,
    },
    "Core.Persistence/Content/Arbitrating/DivergenceOpening.cs": {
        "private static async Task<CustodyResult?> OpenAsync(": 142,
    },
    "Core.Persistence/Content/Arbitrating/Divergences.cs": {
        "Task<ResolutionResult> OnceAsync(": 215,
        "async Task<T?> AsTheSystemAsync<T>(": 144,
        "Task<WaitingDivergences> QueueAsync(": 142,
        "OpenDivergence OpenOf(": 116,
        "Task<bool> WrittenAsync(": 88,
    },
    "Core.Persistence/Content/Assigning/Assignments.cs": {
        "Task<bool> IsMineAsync(": 286,
        "public Assignments(": 118,
        "class Assignments": 118,
        "Task<CustodyOutcome?> RemoveExpiredAsync(": 95,
    },
    "Core.Persistence/Content/Assigning/CampaignAssignments.cs": {
        "Task<CampaignResult> RedistributeAsync(": 91,
    },
    "Core.Persistence/Content/Assigning/Redistribution.cs": {
        "Task<Redistribution> DrawAsync(": 110,
        "int>> Received(": 103,
    },
    "Core.Persistence/Content/Assigning/WorkList.cs": {
        "public WorkList(": 180,
    },
    "Core.Persistence/Content/Campaigning/Campaign.cs": {
        "record Campaign(": 86,
    },
    "Core.Persistence/Content/Campaigning/CampaignOpening.cs": {
        "Bound[] Values(": 374,
        "Refused)> WriteAsync(": 280,
        "IReadOnlySet<long>>> ReadersAsync(": 254,
        "Task<CampaignGround> GroundAsync(": 224,
        "long[] PeopleOf(": 107,
    },
    "Core.Persistence/Content/Campaigning/CampaignRule.cs": {
        "Defect)> OfPeople(": 516,
        "Defect)> OfMaterial(": 451,
        "bool IsPercent(": 395,
        "IReadOnlyList<CampaignDefect> DefectsOf(": 282,
    },
    "Core.Persistence/Content/Campaigning/CampaignWriting.cs": {
        "Task<CampaignResult> OnceAsync(": 428,
    },
    "Core.Persistence/Content/Campaigning/Campaigns.cs": {
        "Campaign CampaignOf(": 568,
        "Task<CampaignResult> OpenAsync(": 521,
    },
    "Core.Persistence/Content/ContentActor.cs": {
        "ContentActor Person(": 241,
        "record ContentActor": 123,
    },
    "Core.Persistence/Content/ContentColumns.cs": {
        "class ContentColumns": 191,
        "public static string ItemText": 127,
        "public static ProtectedColumn PseudonymizedText": 112,
        "public static ProtectedColumn Occurrences": 110,
        "public static ProtectedColumn SanitizedText": 104,
        "public static ProtectedColumn GlossaryMeaning": 99,
        "public static ProtectedColumn RawText": 97,
    },
    "Core.Persistence/Content/ContentTransaction.cs": {
        "Task DeclareInScopeAsync(": 154,
        "internal static void Bind(": 114,
    },
    "Core.Persistence/Content/ItemAccommodation.cs": {
        "public ItemAccommodation(": 156,
    },
    "Core.Persistence/Content/ItemSealing.cs": {
        "SealedContent Seal(": 295,
    },
    "Core.Persistence/Content/MapEntryJson.cs": {
        "List<NewMapEntry> Read(": 104,
    },
    "Core.Persistence/Content/Measuring/Measurements.cs": {
        "public Measurements(": 91,
    },
    "Core.Persistence/Content/Opinions/ReadinessOpinions.cs": {
        "Closed)?> LastCampaignAsync(": 255,
        "public ReadinessOpinions(": 124,
        "Task<OpinionReading> LatestAsync(": 114,
        "Task<string> DigestAsync(": 114,
        "Task<OpinionOutcome> WithRetryAsync(": 95,
        "Task<OpinionOutcome> IssueAsync(": 91,
    },
    "Core.Persistence/Content/ReplicationStore.cs": {
        "Task WriteOccurrencesAsync(": 188,
        "void Common(": 81,
    },
    "Core.Persistence/Content/TaxonomyVersions.cs": {
        "HasCategoryDigests)?> WrittenAsync(": 242,
        "Task CompleteAsync(": 152,
        "Task<string?> RecordAsync(": 151,
        "Task<bool> InsertAsync(": 134,
        "Task<string?> OfCampaignAsync(": 131,
        "Task<List<PreviousTaxonomyVersion>> BeforeAsync(": 130,
    },
}


def measured(text: str, cut: tuple[tuple[int, int, int], ...], file: str) -> list[int]:
    """The weights of the slices ``cut`` of ``file``, whose text is ``text``: the time of the table
    for a member in it, and what the slice already weighed for any other."""
    known = MEASURED.get(file, {})
    raw = text.encode("utf-16-le")
    held = (" ".join(raw[2 * a : 2 * b].decode("utf-16-le").split()) for a, b, _ in cut)
    return [
        next((timed(cost, known[key]) for key in known if key in stretch), cost)
        for stretch, (_, _, cost) in zip(held, cut, strict=True)
    ]


def timed(cost: int, seconds: int) -> int:
    """``cost`` with the weight of ``seconds``; what Stryker does with the slice stays."""
    weight = round(seconds / TOKEN_SECONDS)
    if not isinstance(cost, Cost):
        return weight
    return Cost(weight, cost.suite, cost.inert, cost.once)
