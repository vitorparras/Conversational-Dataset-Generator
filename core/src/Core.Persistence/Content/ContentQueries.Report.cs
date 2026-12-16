namespace Core.Persistence.Content;

/// <summary>The statements of the reports of personal data (requirement of the annotation screens): made by who annotates, listed and decided by who curates.</summary>
public static partial class ContentQueries
{
    /// <summary>Records a report; no row when the same one is already open.</summary>
    internal const string InsertPersonalDataReport =
        "INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) "
        + "VALUES (@domain, @item, @start, @end, @unit, @clearance, @motive, @person) ON CONFLICT DO NOTHING RETURNING id";

    /// <summary>The reports of the domain declared in the state given, the oldest first, a page at a time.</summary>
    internal const string ReadPersonalDataReports =
        $"SELECT {ReportColumns} FROM content.personal_data_report r LEFT JOIN content.item_cleared {ReportJoins} WHERE r.state = @state ORDER BY r.id LIMIT @take OFFSET @skip";

    /// <summary>The report asked for, in the domain declared.</summary>
    internal const string ReadPersonalDataReport =
        $"SELECT {ReportColumns} FROM content.personal_data_report r LEFT JOIN content.item_cleared {ReportJoins} WHERE r.id = @id";

    /// <summary>How many reports of the domain declared stand in each state; no row for a state none is in.</summary>
    internal const string ReadPersonalDataReportCounts = "SELECT state, count(*) FROM content.personal_data_report GROUP BY state";

    /// <summary>Closes an open report with the decision; no row when it was decided already or is not there.</summary>
    internal const string ClosePersonalDataReport =
        "UPDATE content.personal_data_report SET state = @state, decided_by = @person WHERE id = @id AND state = 'open' RETURNING item_id";

    /// <summary>Every report of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyPersonalDataReport = "SELECT pg_catalog.to_jsonb(t)::text FROM content.personal_data_report t ORDER BY id";

    // The clearance is written again at each change of the text of the item: the limits still say the words reported only while it is the same.
    private const string ReportColumns =
        "r.id, r.item_id, r.span_start, r.span_end, r.motive, r.reported_at, r.state, p.name, r.decided_at, c.id IS NOT NULL";

    // Says no table of the content: every statement over one is whole in a constant the list of queries shows.
    private const string ReportJoins =
        "c ON c.id = r.clearance AND c.item_id = r.item_id LEFT JOIN public.person p ON p.id = r.decided_by";
}
