"""The time the mutants of ``Core.Persistence.Content.Exporting`` took, from the logs of the parts 1
and 3 of run 52200262878: the table `measured_cost` reads. A mutant those two left out is estimated
by the number of tests that reach it, the part 2 by that and by the time of its job, and the members
of `ExportRuns.cs`, newer than the run, by their tokens."""

from __future__ import annotations

EXPORTING: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Persistence/Content/Exporting/AskedExport.cs": {
        "static AskedExport Of(": 52,
    },
    "Core.Persistence/Content/Exporting/ExportChecks.cs": {
        "static async Task CloseAsync(": 59,
        "string Of(ExportCheckOutcome": 26,
        "ListedFinding FindingOf(": 26,
    },
    "Core.Persistence/Content/Exporting/ExportContentReader.cs": {
        "Task<ExportGathering> GatherAsync(": 178,
        "IReadOnlyCollection<string>>> NamesAsync(": 153,
        "ContentReadOutcome? MissingOf(": 101,
        "List<string>?>> OpenedAsync(": 38,
        "public ExportContentReader(": 37,
        "ExportGathering? WithoutText(": 27,
    },
    "Core.Persistence/Content/Exporting/ExportDecisions.cs": {
        "Task<CampaignResult> DecideAsync(": 33,
        "CampaignOutcome? KeptFrom(": 17,
        "Task<CampaignResult> ApproveAsync(": 14,
    },
    "Core.Persistence/Content/Exporting/ExportListing.cs": {
        "Task<ExportPage> RequestsAsync(": 19,
    },
    "Core.Persistence/Content/Exporting/ExportReading.cs": {
        "Task<ExportFacts> WholeAsync(": 104,
        "string[] LinesOf(": 89,
        "Task<ExportFacts?> InScopeAsync(": 40,
        "Task<ExportFacts?> ReadAsync(": 25,
        "ExportedVersion VersionOf(": 13,
    },
    "Core.Persistence/Content/Exporting/ExportRecords.cs": {
        "Untold)> ReadAsync(": (0, 184, 133),
        "GatheredItem ItemOf(": 120,
        "Task<GatheredCampaign> CampaignAsync(": 77,
        "int? NumberOf(": 76,
        "GatheredReading ReadingOf(": 43,
        "string? WordOf(": 43,
        "GatheredResolution ResolutionOf(": 14,
        "string? CodeOf(": 13,
    },
    "Core.Persistence/Content/Exporting/ExportRequestDraft.cs": {
        "string Reference": 19,
    },
    "Core.Persistence/Content/Exporting/ExportRequests.cs": {
        "Bound[] Sealed(": 192,
        "Task<CampaignResult> AskAsync(": 121,
        "public ExportRequests(": 57,
    },
    "Core.Persistence/Content/Exporting/ExportRuns.cs": {
        "Task<ExportRunResult> OnceAsync(": 199,
        "Task<ExportRunAsk> AskingAsync(": 179,
        "Task<ExportRunResult?> CheckAsync(": 68,
        "static async Task<int?> StopOfAsync(": 51,
        "Task<ExportRunResult> BlockAsync(": 48,
        "Task<bool> StillCuratesAsync(": 48,
        "Task<ExportRunResult> ClosingAsync(": 42,
        "Task<ExportRunResult> ProduceAsync(": 41,
        "public ExportRuns(": 32,
        "Task<ExportRunAsk> AskAsync(": 21,
    },
    "Core.Persistence/Content/Exporting/ExportTotals.cs": {
        "static ExportTotals Of(": 37,
    },
    "Core.Persistence/Content/Exporting/GatheredItem.cs": {
        "string Text": 21,
    },
}
