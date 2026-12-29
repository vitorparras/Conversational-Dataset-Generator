namespace Core.Persistence.Content;

/// <summary>The statements of the reports of personal data (requirement of the annotation screens): made by who annotates or approved an export, listed and decided by who curates.</summary>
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

    /// <summary>Closes an open report with the decision; no row when it was decided already, is not there or was made by who decides.</summary>
    internal const string ClosePersonalDataReport =
        "UPDATE content.personal_data_report SET state = @state, decided_by = @person WHERE id = @id AND state = 'open' AND reported_by <> @person RETURNING item_id";

    /// <summary>The open reports of the item, in the order of their spans.</summary>
    internal const string ReadOpenReportsOfItem =
        $"SELECT {ReportColumns} FROM content.personal_data_report r LEFT JOIN content.item_cleared {ReportJoins} WHERE r.item_id = @item AND r.state = 'open' "
        + "ORDER BY r.span_start, r.span_end, r.id";

    /// <summary>How many reports of the domain declared were confirmed, by motive; no row for a motive none has.</summary>
    internal const string ReadConfirmedReportCounts = "SELECT motive, count(*) FROM content.personal_data_report WHERE state = 'confirmed' GROUP BY motive";

    /// <summary>How many annotations in force go stale when the text of the item changes; no row for who does not curate the domain declared.</summary>
    internal const string ReadAnnotationsOnSpans = "SELECT n FROM public.annotations_on_spans_of(@item) n WHERE n IS NOT NULL";

    /// <summary>The pseudonymized text of the item, sealed, held until the transaction ends, so that no other report of the item, doubt on it nor change of its text comes between; a weaker lock would let the doubt in.</summary>
    internal const string ReadTextToReplace =
        "SELECT pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, batch_id FROM content.item_text "
        + "WHERE id = @item AND emptied_at IS NULL FOR UPDATE";

    /// <summary>Writes the pseudonymized text of the item with the spans of its confirmed reports replaced, and nothing else of it.</summary>
    internal const string CloseReportedSpans = "UPDATE content.item_text SET pseudonymized_text = @pseudonymized WHERE id = @item";

    /// <summary>True when some report of the item was confirmed, which replaced words the raw text still holds; no row otherwise.</summary>
    internal const string ReadConfirmedReportOfItem = "SELECT true FROM content.personal_data_report WHERE item_id = @item AND state = 'confirmed' LIMIT 1";

    /// <summary>Every report of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyPersonalDataReport = "SELECT pg_catalog.to_jsonb(t)::text FROM content.personal_data_report t ORDER BY id";

    // The clearance is written again at each change of the text of the item: the limits still say the words reported only while it is the same.
    private const string ReportColumns =
        "r.id, r.item_id, r.span_start, r.span_end, r.motive, r.reported_at, r.state, p.name, r.decided_at, c.id IS NOT NULL, r.reported_by";

    // Says no table of the content: every statement over one is whole in a constant the list of queries shows.
    private const string ReportJoins =
        "c ON c.id = r.clearance AND c.item_id = r.item_id LEFT JOIN public.person p ON p.id = r.decided_by";
}
