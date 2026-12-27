using Npgsql;

namespace Core.Persistence.Content.Writing;

/// <summary>The statements of a group sent to the database together and run in their order, each for an item of the group.</summary>
internal sealed class GroupStatements
{
    private readonly NpgsqlBatch batch;
    private readonly Action<int?> at;
    private readonly List<(int Item, NpgsqlBatchCommand Command)> statements = [];

    /// <summary>Statements none of which was sent yet.</summary>
    /// <param name="batch">What carries the statements, in the transaction of the group.</param>
    /// <param name="at">Told the index of the item whose statement the database refused, or null when none of the statements is known to be the one.</param>
    internal GroupStatements(NpgsqlBatch batch, Action<int?> at)
    {
        this.batch = batch;
        this.at = at;
    }

    /// <summary>Adds a statement for the item at the index given, with its parameters, and answers them, for the ones that bind themselves.</summary>
    internal NpgsqlParameterCollection Add(int item, string statement, params NpgsqlParameter[] parameters)
    {
        var command = new NpgsqlBatchCommand(statement);
        command.Parameters.AddRange(parameters);
        batch.BatchCommands.Add(command);
        statements.Add((item, command));
        return command.Parameters;
    }

    /// <summary>Runs the statements and answers the first column of the rows of each one that returns rows, in their order.</summary>
    internal async Task<List<List<object>>> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var reader = await batch.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await ResultsOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (PostgresException refused) when (WriteRefusals.IsOfTheStatement(refused))
        {
            // The type of a statement is known only once the database completed it, so the first without one is the statement refused.
            at(statements.Where(statement => statement.Command.StatementType == StatementType.Unknown).Select(statement => (int?)statement.Item).FirstOrDefault());
            throw;
        }
    }

    private static async Task<List<List<object>>> ResultsOfAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
    {
        List<List<object>> results = [];
        do
        {
            List<object> rows = [];
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(reader.GetValue(0));
            }

            results.Add(rows);
        }
        while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));

        return results;
    }
}
