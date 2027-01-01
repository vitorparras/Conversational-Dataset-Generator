using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The annotations behind the tests of their reach: a version of the taxonomy for the domain, and an annotation of an item, written with its event as the application would and whoever
/// has the item, since an annotation stays after its assignment ends.
/// </summary>
internal static class SeededAnnotations
{
    /// <summary>The name of the version every annotation of these worlds labels with.</summary>
    public const string Version = "ensaio-1";

    /// <summary>The campaign open in the domain declared, as a value of the insertion of an annotation.</summary>
    public const string OpenCampaign = "(SELECT c.id FROM content.campaign c WHERE c.closed_at IS NULL)";

    /// <summary>A comparison that finds no difference, for a world where no divergence is asked about.</summary>
    public static DivergenceComparison Alike => static (_, _, _, _, _) => [];

    private const string Insert =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) "
        + "VALUES (@domain, @author, '" + Version + "', 'item', @item, 'decided', @category, @category, false, 'zqx-eixo/alto', 'created', @item, @item, false, 1, true, " + OpenCampaign + ") RETURNING id";

    private const string Event =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@author, 'annotation', @annotation, 'annotation_recorded', 'administrative_act')";

    private const string InsertReading =
        "INSERT INTO content.span_reading (domain_id, author_id, item_id, campaign_id, taxonomy_version) VALUES (@domain, @author, @item, " + OpenCampaign + ", '" + Version + "') RETURNING id";

    private const string InsertSpan =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, span_start, span_end, span_unit, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id, reading_id) "
        + "VALUES (@domain, @author, '" + Version + "', 'span', @item, @start, @end, 'code-point', 'decided', @category, @category, false, 'zqx-eixo/alto', 'created', @item, @item, false, 1, true, "
        + OpenCampaign + ", @reading) RETURNING id";

    private const string EventOfReading =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@author, 'span_reading', @reading, 'reading_recorded', 'administrative_act')";

    /// <summary>Records the version of the taxonomy in the domain, which an annotation needs before it is written.</summary>
    public static async Task VersionAsync(NpgsqlDataSource app, int domainId)
    {
        var refused = await new TaxonomyVersions(app).RecordAsync(
            [new TaxonomyVersionRow(domainId, $"zqx-dominio-{domainId}", Version, new string('a', 64), "zqx-cat-a\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente\nfora-da-taxonomia")],
            TestContext.Current.CancellationToken);
        Assert.Null(refused);
    }

    /// <summary>Records, as its author, the annotation of the item with the category given, in the campaign that covers it, and answers its identifier.</summary>
    public static async Task<long> RecordAsync(NpgsqlDataSource app, int domainId, long author, long item, string category = "zqx-cat-a")
    {
        var token = TestContext.Current.CancellationToken;
        await SeededCampaigns.CoverAsync(app.ConnectionString, domainId);
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Person(author), domainId, token);
        var annotation = await WriteAsync(transaction, domainId, author, item, category);
        await transaction.CommitAsync(token);
        return annotation;
    }

    /// <summary>Writes, in the transaction of its author, the annotation of the item with the category given and its event, and answers its identifier; nothing is recorded until the transaction commits.</summary>
    public static async Task<long> WriteAsync(ContentTransaction transaction, int domainId, long author, long item, string category = "zqx-cat-a")
    {
        ArgumentNullException.ThrowIfNull(transaction);
        var token = TestContext.Current.CancellationToken;
        await using var insert = transaction.CreateCommand(Insert);
        _ = insert.Parameters.AddWithValue("domain", domainId);
        _ = insert.Parameters.AddWithValue("author", author);
        _ = insert.Parameters.AddWithValue("item", item);
        _ = insert.Parameters.AddWithValue("category", category);
        var annotation = (long)(await insert.ExecuteScalarAsync(token))!;
        await using var recorded = transaction.CreateCommand(Event);
        _ = recorded.Parameters.AddWithValue("author", author);
        _ = recorded.Parameters.AddWithValue("annotation", annotation);
        _ = await recorded.ExecuteNonQueryAsync(token);
        return annotation;
    }

    /// <summary>An annotation of the item with the category given, to be given another target before it is written.</summary>
    public static AnnotationRow Row(int domainId, long author, long? item, string category = "zqx-cat-a") =>
        new(domainId, author, Version, item)
        {
            Categories = category,
            Principal = category,
            PrincipalDerived = false,
            AxisValues = "zqx-eixo/alto",
            Scope = ScopeOf(item),
        };

    /// <summary>The scope of who opened the item alone, a block of its own; of the whole material, with one item read, when no item is given.</summary>
    public static AnnotationScope ScopeOf(long? item) => new(item, item, item is null ? null : false, ItemsRead: 1);

    /// <summary>Records the annotation given, in the campaign that covers it, by the piece of production, which asks for the assignment of its target, and answers what became of it.</summary>
    public static async Task<AnnotationResult> TryRecordAsync(NpgsqlDataSource app, AnnotationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        await SeededCampaigns.CoverAsync(app.ConnectionString, row.DomainId);
        return await StoreAsync(app, new Annotations(app, TimeProvider.System, Alike), await InOpenCampaignAsync(app, row));
    }

    /// <summary>Records the annotation given by the piece given; one of a span is the whole reading of its item, and the identifier answered is the one of the span.</summary>
    public static async Task<AnnotationResult> StoreAsync(NpgsqlDataSource app, Annotations annotations, AnnotationRow row)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        ArgumentNullException.ThrowIfNull(row);
        var token = TestContext.Current.CancellationToken;
        if (row is not { Span: { } span, Corrects: null })
        {
            return await annotations.RecordAsync(row, token);
        }

        var read = await annotations.RecordReadingAsync(new SpanReading(HeaderOf(row), span.Clearance, [row]), token);
        if (read.Id is not { } reading)
        {
            return read;
        }

        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Person(row.AuthorId), row.DomainId, token);
        await using var spans = transaction.CreateCommand("SELECT id FROM content.annotation WHERE reading_id = @reading");
        _ = spans.Parameters.AddWithValue("reading", reading);
        return read with { Id = (long)(await spans.ExecuteScalarAsync(token))! };
    }

    /// <summary>The annotation given without its span and its label, as the reading of the item it is of.</summary>
    public static AnnotationRow HeaderOf(AnnotationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row with { Span = null, Categories = null, Principal = null, PrincipalDerived = null, AxisValues = null };
    }

    /// <summary>Records, as its author and whether or not the item is in their queue, the reading of the item by the one span of the limits given, and answers the identifier of the span.</summary>
    public static async Task<long> RecordSpanAsync(NpgsqlDataSource app, int domainId, long author, long item, (int Start, int End) limits)
    {
        var token = TestContext.Current.CancellationToken;
        await SeededCampaigns.CoverAsync(app.ConnectionString, domainId);
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Person(author), domainId, token);
        var span = await WriteSpanAsync(transaction, domainId, (author, item), limits);
        await transaction.CommitAsync(token);
        return span;
    }

    /// <summary>Writes, in the transaction of its author, what <see cref="RecordSpanAsync"/> records, with the events; nothing is recorded until the transaction commits.</summary>
    public static async Task<long> WriteSpanAsync(ContentTransaction transaction, int domainId, (long Author, long Item) of, (int Start, int End) limits)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        var reading = (long)(await AnsweredAsync(transaction, InsertReading, ("domain", domainId), ("author", of.Author), ("item", of.Item)))!;
        _ = await AnsweredAsync(transaction, EventOfReading, ("author", of.Author), ("reading", reading));
        var span = (long)(await AnsweredAsync(
            transaction,
            InsertSpan,
            ("domain", domainId), ("author", of.Author), ("item", of.Item), ("start", limits.Start), ("end", limits.End), ("category", "zqx-cat-a"), ("reading", reading)))!;
        _ = await AnsweredAsync(transaction, Event, ("author", of.Author), ("annotation", span));
        return span;
    }

    /// <summary>The annotation given as marked in a form of the campaign open now, or of none when none is.</summary>
    public static async Task<AnnotationRow> InOpenCampaignAsync(NpgsqlDataSource app, AnnotationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var token = TestContext.Current.CancellationToken;
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Person(row.AuthorId), row.DomainId, token);
        await using var open = transaction.CreateCommand("SELECT " + OpenCampaign);
        return row with { Campaign = await open.ExecuteScalarAsync(token) as long? };
    }

    private static async Task<object?> AnsweredAsync(ContentTransaction transaction, string statement, params (string Name, object Value)[] parameters)
    {
        await using var command = transaction.CreateCommand(statement);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
