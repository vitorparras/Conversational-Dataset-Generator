using Core.Export.Writing;

namespace Core.Export.Tests.Writing;

/// <summary>
/// Three people over seven messages and one that was not decidable: a message that repeats another, one read once, one whose principal is chosen by a person and tied by the other, a reading made
/// after seeing another, and second passes.
/// </summary>
internal static class MeasuredCase
{
    internal const string A = DatasetCase.PersonA;
    internal const string B = DatasetCase.PersonB;
    internal const string C = "ZQC-444";
    internal const string Undecidable = "ZQM6";

    internal static readonly DatasetContent Content = Of(
        [
            Reading("ZQM1", A, "zqx-a", "zqx-e/alto"), Reading("ZQM1", B, "zqx-a", "zqx-e/alto"), Reading("ZQM1", C, "zqx-a zqx-b", "zqx-e/baixo"),
            Reading("ZQM2", A, "zqx-b zqx-a", "zqx-e/alto"), Reading("ZQM2", B, "zqx-b"),
            Reading("ZQM3", A, "zqx-b", "zqx-e/alto"), Reading("ZQM3", B, "zqx-a", "zqx-e/baixo"),
            Reading("ZQM4", A, "zqx-b"), Reading("ZQM4", B, "zqx-b") with { IsIndependent = false },
            Reading("ZQM5", A, "zqx-a zqx-b") with { IsPrincipalDerived = true }, Reading("ZQM5", B, "zqx-a"),
            Reading(Undecidable, A, "zqx-a"), Reading(Undecidable, B, "zqx-b"),
            Reading("ZQM7", B, "zqx-b", "zqx-e/alto"), Reading("ZQM7", C, "zqx-c zqx-b", "zqx-e/alto"),
            Reading("ZQM8", B, "zqx-b"), new() { Item = "ZQM8", Person = C, IsPrincipalDerived = false, UndecidedReason = "zqx-motivo" },
            Again("ZQM1", A, "zqx-c"), Again("ZQM2", A, "zqx-b"), Again("ZQM4", A, "zqx-b"), Again("ZQM7", B, "zqx-b"),
            Reading("ZQM1", A, "zqx-c") with { Item = null, Conversation = DatasetCase.FirstConversation },
        ],
        new Dictionary<string, long> { ["ZQM1"] = 920078, ["ZQM3"] = 920078 },
        [Undecidable]);

    /// <summary>The set of a campaign with these readings, of which nothing is missing.</summary>
    /// <param name="readings">Everything the people said.</param>
    /// <param name="contents">The content each item shares with another, the ones apart included.</param>
    /// <param name="undecidable">The items that leave by their readings alone.</param>
    internal static DatasetContent Of(DatasetReading[] readings, Dictionary<string, long> contents, string[] undecidable)
    {
        string[] codes = [.. readings.Select(reading => reading.Item).OfType<string>().Distinct()];
        string[] leaving = [.. codes.Except(undecidable)];
        return DatasetCase.Content with
        {
            Selection = DatasetCase.Content.Selection with { Items = leaving, Undecidable = undecidable, LeftOut = [new("neither", undecidable.Length)] },
            Items =
            [
                .. leaving.Select((code, place) => DatasetCase.Content.Items[0] with
                {
                    Code = code, Position = place + 1, RepeatedContent = contents.TryGetValue(code, out var content) ? content : null,
                })
            ],
            Readings = readings,
            Resolutions = [new("ZQM7", B, "zqx-motivo", null)],
            Campaign = DatasetCase.Content.Campaign with
            {
                Rules = DatasetCase.Content.Campaign.Rules with { PairPercent = 50, RepeatPercent = 40 },
                People = [new(C, HasLeft: false), new(B, HasLeft: false), new(A, HasLeft: false)],
                Drawn = [.. codes.Select(code => new DatasetDrawnItem(code, [], contents.ContainsKey(code)))],
            },
            Taxonomy = new DatasetTaxonomy(
                """
                { "version": "ensaio-1",
                  "categories": [{"id": "zqx-a", "label": "A"}, {"id": "zqx-b", "label": "B"}, {"id": "zqx-c", "label": "C"}, {"id": "zqx-d", "label": "D"}],
                  "axes": [{"id": "zqx-e", "label": "E", "values": [{"id": "alto", "label": "V"}, {"id": "baixo", "label": "W"}]}] }
                """,
                []),
        };
    }

    /// <summary>What a person said, the first of the categories being the principal.</summary>
    internal static DatasetReading Reading(string item, string person, string categories, params string[] values) => new()
    {
        Item = item,
        Person = person,
        Categories = categories.Split(' '),
        Principal = categories.Split(' ')[0],
        IsPrincipalDerived = false,
        AxisValues = values,
    };

    internal static DatasetReading Again(string item, string person, string categories) => Reading(item, person, categories) with { IsSecondPass = true, IsIndependent = false };
}
