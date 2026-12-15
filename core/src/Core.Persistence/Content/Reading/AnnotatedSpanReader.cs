using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// Resolves an annotation of a span, or a span of the support of an annotation, to the words marked or to a refusal, never to the words beside them (requirement 009). A stale annotation opens no text; otherwise the text
/// is opened as any reading of a person, recorded in the chain, and the mark is asked again after it, so that a text changed in between gives no words either.
/// </summary>
public sealed class AnnotatedSpanReader
{
    private readonly NpgsqlDataSource dataSource;
    private readonly MaterialReader material;
    private readonly Func<string, int, int, string> cut;

    /// <summary>The reader over the database, the opening of the texts and the cut of the core.</summary>
    /// <param name="dataSource">The database the annotation is read from.</param>
    /// <param name="material">Opens the text of the item, with its reading recorded.</param>
    /// <param name="cut">The words between two limits in code points, as the text boundaries of the core cut them.</param>
    public AnnotatedSpanReader(NpgsqlDataSource dataSource, MaterialReader material, Func<string, int, int, string> cut)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(cut);
        this.dataSource = dataSource;
        this.material = material;
        this.cut = cut;
    }

    /// <summary>The words the annotation points to, or why there are none.</summary>
    /// <param name="actor">The person who reads.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="annotationId">The annotation of a span.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<AnnotatedSpanRead> ReadAsync(ContentActor actor, int domainId, long annotationId, CancellationToken cancellationToken) =>
        ResolvedAsync(actor, domainId, (ContentQueries.ReadAnnotatedSpan, annotationId), cancellationToken);

    /// <summary>The words a span of the support points to, or why there are none.</summary>
    /// <param name="actor">The person who reads.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="supportId">The span of the support.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<AnnotatedSpanRead> ReadSupportAsync(ContentActor actor, int domainId, long supportId, CancellationToken cancellationToken) =>
        ResolvedAsync(actor, domainId, (ContentQueries.ReadSupportSpan, supportId), cancellationToken);

    private async Task<AnnotatedSpanRead> ResolvedAsync(ContentActor actor, int domainId, (string Statement, long Id) asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (await TargetAsync(actor, domainId, asked, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return new AnnotatedSpanRead(AnnotatedSpanOutcome.NotFound);
        }

        if (target.Stale)
        {
            return new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale);
        }

        var block = await material.OpenAsync(actor, domainId, [target.ItemId], cancellationToken).ConfigureAwait(false);
        if (await TargetAsync(actor, domainId, asked, cancellationToken).ConfigureAwait(false) is not { Stale: false })
        {
            return new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale);
        }

        var opened = block.Outcome == ContentReadOutcome.Read ? block.Items[0] : null;
        return opened?.Text is { } text
            ? new AnnotatedSpanRead(AnnotatedSpanOutcome.Read) { Text = cut(text, target.Start, target.End) }
            : new AnnotatedSpanRead(AnnotatedSpanOutcome.NotOpened) { Item = opened?.Outcome ?? block.Outcome };
    }

    private async Task<Target?> TargetAsync(ContentActor actor, int domainId, (string Statement, long Id) asked, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using var transactionScope = transaction.ConfigureAwait(false);
        var command = transaction.CreateCommand(asked.Statement);
        await using var commandScope = command.ConfigureAwait(false);
        _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = asked.Id });
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using var readerScope = reader.ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? new Target(reader.GetInt64(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetBoolean(3))
            : null;
    }

    private sealed record Target(long ItemId, int Start, int End, bool Stale);
}
