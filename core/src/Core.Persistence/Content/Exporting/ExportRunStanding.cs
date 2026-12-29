using Npgsql;

namespace Core.Persistence.Content.Exporting;

/// <summary>How a production of an export stands: still open, ready or stopped at a check.</summary>
/// <param name="Id">The production.</param>
/// <param name="EndedAt">When it ended; none while it is open.</param>
/// <param name="StoppedAt">The check that stopped it, only when one did.</param>
/// <param name="Content">The digest of its content, only when it is ready.</param>
/// <param name="Seal">How many events the seal accepted counts, only when it ended with one.</param>
public sealed record ExportRunStanding(long Id, DateTimeOffset? EndedAt, ExportRunCheck? StoppedAt, string? Content, long? Seal)
{
    /// <summary>The production whose columns start at the place given of the row; none when it has none.</summary>
    internal static ExportRunStanding? Of(NpgsqlDataReader row, int first = 0)
    {
        if (row.IsDBNull(first))
        {
            return null;
        }

        return new ExportRunStanding(
            row.GetInt64(first),
            row.IsDBNull(first + 1) ? null : row.GetFieldValue<DateTimeOffset>(first + 1),
            row.IsDBNull(first + 2) ? null : (ExportRunCheck)row.GetInt32(first + 2),
            row.IsDBNull(first + 3) ? null : row.GetString(first + 3),
            row.IsDBNull(first + 4) ? null : row.GetInt64(first + 4));
    }
}
