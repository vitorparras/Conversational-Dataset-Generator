using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Ingestion;

/// <summary>What the review of a batch asks of the database inside a transaction of the chain: declare the domain, read the batch, list the items, change the row.</summary>
internal static class ReviewStatements
{
    internal const string AcceptedState = "accepted";

    /// <summary>The finding the row keeps when the review stops at an item without the pseudonymized text (issue 946), never one of personal data.</summary>
    internal const string AbsentFinding = "sem_pseudonimizado";

    /// <summary>The finding the row keeps for the review that stopped at a withheld item, never one of personal data.</summary>
    internal const string WithheldFinding = "item_retido";
    private const int StateColumn = 0;
    private const int SampleColumn = 1;
    private const int SampledAtColumn = 2;
    private const int ReviewerColumn = 3;
    private const int ReviewedAtColumn = 4;
    private const int FindingColumn = 5;
    private const int ReviewedPositionColumn = 6;
    private const int FindingPositionColumn = 7;

    internal static NpgsqlParameter Id(string name, long value) => new(name, NpgsqlDbType.Bigint) { Value = value };

    internal static async Task DeclareDomainAsync(CustodyScope scope, int domainId, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(ContentTransaction.Declare);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.AddWithValue("domain", domainId.ToString(CultureInfo.InvariantCulture));
            _ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task<int> ChangeAsync(CustodyScope scope, string statement, CancellationToken cancellationToken, params NpgsqlParameter[] parameters)
    {
        var command = scope.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            foreach (var parameter in parameters)
            {
                _ = command.Parameters.Add(parameter);
            }

            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task<long[]> NumbersAsync(CustodyScope scope, int domainId, long batchId, CancellationToken cancellationToken)
    {
        _ = await ChangeAsync(scope, ReviewQueries.TakeTurn, cancellationToken, Id("id", batchId)).ConfigureAwait(false);
        var command = scope.CreateCommand(ReviewQueries.ItemNumbers);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(Id("id", batchId));
            _ = command.Parameters.Add(new NpgsqlParameter("domain", NpgsqlDbType.Integer) { Value = domainId });
            var listed = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return (long[])listed!;
        }
    }

    /// <summary>Removes the material of a batch rejected by its review, in the transaction that rejects it: the marks, the occurrences, the markers, the maps and the items.</summary>
    internal static async Task RemoveMaterialAsync(CustodyScope scope, long batchId, CancellationToken cancellationToken)
    {
        string[] statements =
            [ContentQueries.RemoveBatchMarks, ContentQueries.RemoveBatchOccurrences, ContentQueries.RemoveBatchItemMarkers, ContentQueries.RemoveBatchMaps, ContentQueries.RemoveBatchItems];
        foreach (var statement in statements)
        {
            _ = await ChangeAsync(scope, statement, cancellationToken, Id("id", batchId)).ConfigureAwait(false);
        }
    }

    /// <summary>The last place to ask about when the question is the whole sample, whatever its size.</summary>
    internal const int WholeSample = int.MaxValue;

    /// <summary>Whether every item of the sample of the batch, from the first place to the one given, has the pseudonymized text that the review reads.</summary>
    internal static Task<bool> PseudonymizedAsync(CustodyScope scope, long batchId, int upTo, CancellationToken cancellationToken) =>
        AskAsync(scope, (ContentQueries.ReadSamplePseudonymized, batchId, upTo), cancellationToken);

    /// <summary>Whether an item of the sample of the batch, from the first place to the one given, is withheld, which the review neither reads nor passes.</summary>
    internal static Task<bool> WithheldAsync(CustodyScope scope, long batchId, int upTo, CancellationToken cancellationToken) =>
        AskAsync(scope, (ContentQueries.ReadSampleWithheld, batchId, upTo), cancellationToken);

    /// <summary>The refusal of a review that reached a withheld item up to the place given, or null when none is withheld there.</summary>
    internal static async Task<BatchReviewOutcome?> WithheldOutcomeAsync(CustodyScope scope, long batchId, int upTo, CancellationToken cancellationToken) =>
        await WithheldAsync(scope, batchId, upTo, cancellationToken).ConfigureAwait(false) ? BatchReviewOutcome.Withheld : null;

    /// <summary>The refusal of a step at the item of the place given when it is withheld, or null when it is not.</summary>
    internal static async Task<BatchReviewOutcome?> ItemWithheldOutcomeAsync(CustodyScope scope, long batchId, int place, CancellationToken cancellationToken) =>
        await AskAsync(scope, (ContentQueries.ReadSampleItemWithheld, batchId, place), cancellationToken).ConfigureAwait(false) ? BatchReviewOutcome.Withheld : null;

    internal static async Task<BatchReview?> HeldAsync(CustodyScope scope, long batchId, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(ContentQueries.ReadBatchReview);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(Id("id", batchId));
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Row(reader) : null;
            }
        }
    }

    /// <summary>
    /// Why an open batch cannot be accepted, or null when it can: it would be accepted without a review that found nothing, before every place of the sample was marked, or with an item
    /// of it without the pseudonymized text or withheld, which the database refuses as well (issue 946).
    /// </summary>
    /// <param name="scope">The transaction that closes the batch.</param>
    /// <param name="batchId">The batch.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<BatchOutcome?> AcceptanceRefusalAsync(CustodyScope scope, long batchId, CancellationToken cancellationToken)
    {
        if (await WithheldAsync(scope, batchId, WholeSample, cancellationToken).ConfigureAwait(false))
        {
            return BatchOutcome.Withheld;
        }

        var review = await HeldAsync(scope, batchId, cancellationToken).ConfigureAwait(false);
        return review is { ReviewerId: not null, Finding: null, Sample: { } sample } && review.ReviewedPosition == sample.Count
            && await PseudonymizedAsync(scope, batchId, WholeSample, cancellationToken).ConfigureAwait(false)
            ? null
            : BatchOutcome.ReviewMissing;
    }

    private static async Task<bool> AskAsync(CustodyScope scope, (string Statement, long BatchId, int UpTo) question, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(question.Statement);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(Id("id", question.BatchId));
            _ = command.Parameters.Add(new NpgsqlParameter("upto", NpgsqlDbType.Integer) { Value = question.UpTo });
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }
    }

    private static List<long> Numbers(string sample) => [.. sample.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(number => long.Parse(number, CultureInfo.InvariantCulture))];

    private static DateTimeOffset? Moment(NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetFieldValue<DateTimeOffset>(column);

    private static BatchReview Row(NpgsqlDataReader reader) => new(
        Enum.Parse<BatchState>(reader.GetString(StateColumn), ignoreCase: true),
        reader[SampleColumn] is string sample ? Numbers(sample) : null,
        Moment(reader, SampledAtColumn),
        reader[ReviewerColumn] as long?,
        Moment(reader, ReviewedAtColumn),
        reader[FindingColumn] as string,
        reader.GetInt32(ReviewedPositionColumn),
        reader[FindingPositionColumn] as int?);
}
