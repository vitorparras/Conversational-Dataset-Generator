using System.Globalization;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.People;

/// <summary>
/// The notices of the people: what the system tells a person without any message leaving it. A notice has a code from a closed list and, for a password set again, the number of
/// sessions that ended, and is written with the act it tells of, or, for a grant that ends (#596), the grant it points to, written once by the daily round; marking it as read takes it
/// from the list of that person and keeps the row.
/// A person lists and marks only their own: another person's identifier finds nothing.
/// </summary>
public sealed class PersonNotices
{
    private const int IdColumn = 0;
    private const int CodeColumn = 1;
    private const int SessionsColumn = 2;
    private const int CreatedColumn = 3;
    private const int DomainColumn = 4;
    private const int GranteeColumn = 5;
    private const int FunctionColumn = 6;
    private const int GrantedColumn = 7;
    private const int ExpiresColumn = 8;
    private const int PurposeColumn = 9;
    private const string PersonParameter = "person";
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The notices are kept in the database of the data source, in the role it logs in as.</summary>
    public PersonNotices(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>The notices of the person that were not read, the newest first; empty when there is none.</summary>
    public async Task<IReadOnlyList<PersonNotice>> UnreadAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(NoticeStatements.Unread);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, PersonParameter, NpgsqlDbType.Bigint, personId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await NoticesOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Marks the notice as read and says it is theirs, read before or now; false when it is not theirs or does not exist, the same answer for both.</summary>
    public async Task<bool> MarkReadAsync(long personId, long noticeId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(NoticeStatements.MarkRead);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, noticeId);
            PersonQueries.Add(command, PersonParameter, NpgsqlDbType.Bigint, personId);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }
    }

    /// <summary>Tells each grant in force that ends within the lead to who answers for it (#113 CA-3), once per grant; returns how many of those grants had nobody to tell.</summary>
    public async Task<int> NotifyEndingGrantsAsync(int leadDays, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(NoticeStatements.NotifyEnding);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "lead", NpgsqlDbType.Integer, leadDays);
            PersonQueries.Add(command, "curation", NpgsqlDbType.Text, PersonFunctions.Curation);
            return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        }
    }

    /// <summary>How many notices of the person were not read.</summary>
    public async Task<int> UnreadCountAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(NoticeStatements.UnreadCount);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, PersonParameter, NpgsqlDbType.Bigint, personId);
            return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        }
    }

    private static NoticeCode CodeOf(string code) => code switch
    {
        NoticeStatements.PasswordReset => NoticeCode.PasswordReset,
        NoticeStatements.DomainReadOnly => NoticeCode.DomainReadOnly,
        NoticeStatements.GrantEnding => NoticeCode.GrantEnding,
        _ => throw new InvalidOperationException("The database holds a notice code the code does not know."),
    };

    private static async Task<IReadOnlyList<PersonNotice>> NoticesOfAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
    {
        var notices = new List<PersonNotice>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var sessions = await reader.IsDBNullAsync(SessionsColumn, cancellationToken).ConfigureAwait(false) ? (int?)null : reader.GetInt32(SessionsColumn);
            var created = await reader.GetFieldValueAsync<DateTimeOffset>(CreatedColumn, cancellationToken).ConfigureAwait(false);
            notices.Add(new PersonNotice(reader.GetInt64(IdColumn), CodeOf(reader.GetString(CodeColumn)), sessions, created, await GrantOfAsync(reader, cancellationToken).ConfigureAwait(false)));
        }

        return notices;
    }

    private static async Task<EndingGrant?> GrantOfAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
    {
        if (await reader.IsDBNullAsync(DomainColumn, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var purpose = await reader.IsDBNullAsync(PurposeColumn, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(PurposeColumn);
        var granted = await reader.GetFieldValueAsync<DateTimeOffset>(GrantedColumn, cancellationToken).ConfigureAwait(false);
        var expires = await reader.GetFieldValueAsync<DateTimeOffset>(ExpiresColumn, cancellationToken).ConfigureAwait(false);
        return new EndingGrant(reader.GetString(DomainColumn), reader.GetString(GranteeColumn), reader.GetString(FunctionColumn), granted, expires, purpose);
    }
}
