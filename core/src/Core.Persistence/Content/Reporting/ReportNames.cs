namespace Core.Persistence.Content.Reporting;

/// <summary>The names the table keeps for the motives and the states of a report; the database accepts no other.</summary>
internal static class ReportNames
{
    internal static string Of(ReportMotive motive) => motive switch
    {
        ReportMotive.Name => "name",
        ReportMotive.Place => "place",
        ReportMotive.Context => "context",
        ReportMotive.Contact => "contact",
        ReportMotive.Credential => "credential",
        ReportMotive.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(motive), motive, message: null),
    };

    internal static string Of(ReportState state) => state switch
    {
        ReportState.Open => "open",
        ReportState.Confirmed => "confirmed",
        ReportState.Rejected => "rejected",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, message: null),
    };

    internal static ReportMotive MotiveOf(string name) => Enum.GetValues<ReportMotive>().Single(motive => string.Equals(Of(motive), name, StringComparison.Ordinal));

    internal static ReportState StateOf(string name) => Enum.GetValues<ReportState>().Single(state => string.Equals(Of(state), name, StringComparison.Ordinal));
}
