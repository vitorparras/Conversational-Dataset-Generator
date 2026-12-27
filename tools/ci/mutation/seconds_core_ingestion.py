"""The time the mutants of ``Core.Ingestion`` took, from the logs of runs
52180410855 and 52151642296: the table `measured_cost` reads. A mutant neither run reached has a
time estimated from the tests that cover it."""

from __future__ import annotations

CORE_INGESTION: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Ingestion/CommentRule.cs": {
        "ConferenceResult Confer(": 14,
    },
    "Core.Ingestion/ConversationOrder.cs": {
        "static class ConversationOrder": 11,
        "bool Reaches(": 11,
    },
    "Core.Ingestion/ConversationRule.cs": {
        "ConferenceResult Confer(": 14,
    },
    "Core.Ingestion/Deciding/DestinationPolicy.cs": {
        "Destination NameDestination(": 23,
    },
    "Core.Ingestion/Entrance/SubmissionGate.cs": {
        "Task<byte[]> TakeAsync(": 22,
    },
    "Core.Ingestion/Pseudonymizing/MarkerDraw.cs": {
        "Marker Draw(": 19,
    },
    "Core.Ingestion/Pseudonymizing/MarkerKinds.cs": {
        "string Prefix(": 182,
    },
    "Core.Ingestion/Pseudonymizing/NameFolding.cs": {
        "string> PlainOf": 56,
    },
    "Core.Ingestion/ReadMaterial.cs": {
        "sealed record ReadMaterial": 14,
    },
    "Core.Ingestion/ReadOutcome.cs": {
        "ReadOutcome Read(": 16,
    },
    "Core.Ingestion/Reading/ConversationMessages.cs": {
        "bool TryAll(": 47,
        "bool TryRead(": 25,
        "bool TryUnit(": 21,
        "bool IsKnown(": 20,
    },
    "Core.Ingestion/Reading/ExportedConversationReader.cs": {
        "ReadOutcome Interpret(": 81,
        "ReadOutcome Read(": 48,
        "ReadOutcome Whole(": 39,
        "JsonDocumentOptions Strict": 13,
        "bool IsKnown(": 10,
    },
    "Core.Ingestion/Reading/ExportedHead.cs": {
        "bool NamesTheFormat(": 20,
    },
    "Core.Ingestion/Reading/ExternalReferences.cs": {
        "bool Found(": 68,
        "bool Drive(": 30,
        "bool Reads(": 25,
        "bool Rooted(": 22,
    },
    "Core.Ingestion/Reading/JsonEnds.cs": {
        "static class JsonEnds": 15,
    },
    "Core.Ingestion/Reading/JsonMembers.cs": {
        "bool TryText(": 80,
        "static class JsonMembers": 48,
    },
    "Core.Ingestion/Reading/JsonNesting.cs": {
        "bool Exceeds(": 109,
        ") Inside(": 38,
    },
    "Core.Ingestion/RuleChecks.cs": {
        "ConferenceResult? Refusal(": 14,
    },
    "Core.Ingestion/Sanitizing/DateTraces.cs": {
        "Regex Traces": 185,
        "IEnumerable<ResidueSpan> Find(": 53,
    },
    "Core.Ingestion/Sanitizing/DestinationsStep.cs": {
        "End)> Groups(": 65,
        "StepScope? Scope": 16,
        "IReadOnlyList<SanitizationEdit> Edits(": 15,
        "SanitizationEdit? Removal(": 15,
        "bool Removes(": 10,
    },
    "Core.Ingestion/Sanitizing/DocumentNames.cs": {
        "Range WordBefore(": 111,
        "bool EndsASentence(": 35,
        "bool ComeBefore(": 23,
        "bool IsLetter(": 19,
        "bool IsAmong(": 17,
        "bool IsInWord(": 15,
    },
    "Core.Ingestion/Sanitizing/EncodingRepairStep.cs": {
        "int? Decoded(": 155,
        "LinkedListNode<Point>[] Pass(": 70,
        "int ByteOf(": 70,
        ") Repair(": 59,
        ") ReadingsAt(": 59,
        "bool RepairAt(": 52,
        "LinkedListNode<Point> OpeningOf(": 43,
        "int[] windows1252": 38,
        "Sequence[] sequences": 28,
        "bool ReadsAsWritten(": 26,
        "StepScope? Scope": 25,
    },
    "Core.Ingestion/Sanitizing/FormatArtifactStep.cs": {
        "List<Page> Pages(": 130,
        "void AddWritten(": 37,
        "string PatternOf(": 29,
        "int Depth(": 24,
        ") Found(": 20,
        "StepScope? Scope": 11,
    },
    "Core.Ingestion/Sanitizing/IdentifierNumbers.cs": {
        "int NoteAt(": 257,
        "SanitizationMarker? MarkerOf(": 231,
        "Next)? LaidOut(": 135,
        "bool IsEnclosed(": 122,
        "int Beside(": 122,
        "IEnumerable<IdentifierSpan> Find(": 111,
        "int Opened(": 109,
        "bool UnitAfter(": 107,
        "record Layout(": 92,
        "bool CurrencyBefore(": 84,
        "IEnumerable<IdentifierSpan> SpansOf(": 59,
        "bool Passes(": 48,
        "SanitizationMarker? LayoutOf(": 46,
        "bool IsKept(": 28,
        "string ShapeOf(": 15,
        "List<int> CutsOf(": 14,
    },
    "Core.Ingestion/Sanitizing/IdentifierPoints.cs": {
        "bool IsSignOfValue(": 124,
        "bool IsInvisible(": 97,
        "bool IsDash(": 93,
        "bool IsDigit(": 88,
        "int Visible(": 86,
        "bool IsGap(": 72,
        "bool IsAsciiLetter(": 39,
        "bool IsHex(": 39,
        "bool IsOneDigit(": 37,
        "bool IsSpace(": 31,
        "bool IsNumberMark(": 18,
    },
    "Core.Ingestion/Sanitizing/IdentifierSpan.cs": {
        "sealed record IdentifierSpan": 270,
        "IdentifierSpan[] Kept(": 34,
    },
    "Core.Ingestion/Sanitizing/IdentifierStep.cs": {
        "StepScope? Scope": 52,
        "IReadOnlyList<SanitizationEdit> Edits(": 18,
        "public IdentifierStep(": 17,
        "string Name": 16,
    },
    "Core.Ingestion/Sanitizing/IdentifierWords.cs": {
        "IEnumerable<IdentifierSpan> Find(": 180,
        "int DomainEnd(": 171,
        "int Closed(": 128,
        "int Matched(": 110,
        "int NameEnd(": 94,
        "int LocalStart(": 88,
        "int Past(": 88,
        "IdentifierSpan? Address(": 87,
        "bool DeviceSeparator(": 45,
        "int BeforeDate(": 45,
        "bool IsDomain(": 44,
        "bool IsDot(": 33,
        "bool IsEllipsis(": 31,
        "int LastDot(": 29,
        "bool Bounded(": 26,
        "bool IsAddressWord(": 25,
        "bool GoesOn(": 16,
        "bool PlateSeparator(": 14,
        "bool IsLocal(": 13,
    },
    "Core.Ingestion/Sanitizing/NumberRuns.cs": {
        "Gap GapFrom(": 257,
        "Run From(": 168,
        "Gap GapAfter(": 115,
        "bool IsUsual(": 90,
        "bool EndsAnItem(": 37,
    },
    "Core.Ingestion/Sanitizing/NumberShapes.cs": {
        "bool IsPhone(": 154,
        "bool IsPlainNumber(": 131,
        "string WithoutDecimals(": 93,
        "bool IsRange(": 84,
        "bool IsTime(": 68,
        "bool IsDate(": 58,
        "bool IsDateOrTime(": 53,
        "bool IsDayAndMonth(": 47,
        "bool IsDigits(": 43,
        "bool IsMonth(": 32,
        "char SeparatorOf(": 24,
        "bool IsMinute(": 15,
        "bool IsAccount(": 12,
        "bool IsDateOrTimeAlone(": 12,
        "bool IsHour(": 11,
    },
    "Core.Ingestion/Sanitizing/ResidueForms.cs": {
        "IReadOnlyList<ResidueSpan> Find(": 134,
        "Regex Drawn": 111,
        "IReadOnlyList<ResidueWord> Words(": 53,
    },
    "Core.Ingestion/Sanitizing/SanitizationMarkers.cs": {
        "static class SanitizationMarkers": 17,
    },
    "Core.Ingestion/Sanitizing/SanitizationResult.cs": {
        "SanitizationResult Of(": 13,
    },
    "Core.Ingestion/Sanitizing/SanitizationSteps.cs": {
        "sealed class SanitizationSteps": 69,
    },
    "Core.Ingestion/Sanitizing/SanitizationTrail.cs": {
        "internal SanitizationTrail(": 35,
    },
    "Core.Ingestion/Sanitizing/SanitizedText.cs": {
        "sealed record SanitizedText": 27,
    },
    "Core.Ingestion/Sanitizing/Sanitizer.cs": {
        "List<Carry> Carried(": 48,
        "SanitizationResult Sanitize(": 46,
        "List<DecidedOccurrence> Checked(": 18,
        "string Apply(": 12,
    },
    "Core.Ingestion/Sanitizing/TrailJson.cs": {
        "JsonSerializerOptions Create(": 223,
    },
    "Core.Ingestion/Sanitizing/TrailStep.cs": {
        "TrailStep Of(": 94,
        "TrailSpan Map(": 36,
        "bool Removes(": 34,
        "private TrailStep(": 32,
    },
    "Core.Ingestion/Sanitizing/WholeRemovals.cs": {
        "SanitizationEdit Reached(": 103,
        "static class WholeRemovals": 63,
    },
    "Core.Ingestion/Sanitizing/WrittenDateStep.cs": {
        "StepScope? Scope": 49,
        "public WrittenDateStep(": 20,
        "IReadOnlyList<SanitizationEdit> Edits(": 16,
    },
    "Core.Ingestion/Sanitizing/WrittenDates.cs": {
        "char PlainOf(": (73, 49, 193, 104, 50, 0),
        "List<IdentifierSpan> Find(": 296,
        "Regex Written": 224,
        "int LengthOf(": 167,
        "ValueMatch Next(": 51,
        "List<Range> Taken(": 29,
    },
}
