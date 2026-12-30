using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>What the superuser reads of a database, past the row policy of each domain.</summary>
internal static class SuperuserReading
{
    /// <summary>The text the statement answers, or null.</summary>
    public static async Task<string?> TextAsync(ScratchDatabase database, string statement)
    {
        await using var source = NpgsqlDataSource.Create(database.SuperuserConnectionString);
        await using var command = source.CreateCommand(statement);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
