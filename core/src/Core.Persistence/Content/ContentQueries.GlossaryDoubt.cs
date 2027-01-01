namespace Core.Persistence.Content;

/// <summary>The statements of the doubts about a term, whose word is stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Raises a doubt in the name of the person, open and dated by the database, and answers its number by the sequence, since who raises a doubt does not read it back.</summary>
    internal const string InsertGlossaryDoubt =
        "INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by) VALUES (@domain, @item, @term, @epoch, @wrapped, @person) "
        + "RETURNING currval('content.glossary_doubt_id_seq')";

    /// <summary>The doubts of the domain declared that no entry answered, but for one refused, and whose term did not go with the text, the newest first.</summary>
    internal const string ReadOpenGlossaryDoubts =
        "SELECT id, item_id, raised_at, term, dek_epoch, dek_wrapped FROM content.glossary_doubt "
        + "WHERE (answered_by IS NULL OR EXISTS (SELECT 1 FROM content.glossary_entry r WHERE r.id = answered_by AND r.state = 'refused')) AND dek_epoch IS NOT NULL ORDER BY id DESC";

    /// <summary>Answers the doubts given with the entry, a row for each one it closed; one answered meanwhile, or whose term went with the text, stays as it is.</summary>
    internal const string CloseGlossaryDoubts =
        "UPDATE content.glossary_doubt SET answered_by = @entry WHERE id = ANY(@doubts) "
        + "AND (answered_by IS NULL OR EXISTS (SELECT 1 FROM content.glossary_entry r WHERE r.id = answered_by AND r.state = 'refused')) AND dek_epoch IS NOT NULL RETURNING id";

    /// <summary>Every doubt of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyGlossaryDoubt = "SELECT pg_catalog.to_jsonb(t)::text FROM content.glossary_doubt t ORDER BY id";

    /// <summary>The keys of the doubts wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderDoubtKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_doubt WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the doubts after the one given, a batch at a time.</summary>
    internal const string ReadDoubtKeysAfter =
        "SELECT id, dek_epoch, dek_wrapped FROM content.glossary_doubt WHERE id > @after AND dek_epoch IS NOT NULL ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of a doubt; one whose key went with the text meanwhile gets none back.</summary>
    internal const string RewrapDoubtKey = "UPDATE content.glossary_doubt SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id AND dek_epoch IS NOT NULL";
}
