using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Content.Writing;

/// <summary>What the writer does with a refusal of the database: write everything again, or say it with the exception of its own.</summary>
internal static class WriteRefusals
{
    /// <summary>
    /// Whether the attempt conflicted with another writing and is written again while attempts are left: the database serialized it behind another writing, or the event of the clearance
    /// met another writing at the same link of the chain; the attempt that follows sees what the other committed, and writes everything again after it.
    /// </summary>
    internal static bool Conflicts(PostgresException refused) =>
        refused.SqlState == PostgresErrorCodes.SerializationFailure || IsCollision(refused);

    /// <summary>
    /// Whether the refusal is of the statement that was running, and so of its item. A conflict is with another writing; the batch that is not open and the chain that failed its last
    /// verification refuse every item; and an error that ends the session, a lack of resources, a failure of the system and a statement the server stopped are of the server.
    /// </summary>
    internal static bool IsOfTheStatement(PostgresException refused) =>
        refused.InvariantSeverity == "ERROR"
        && refused.SqlState is not (PostgresErrorCodes.DeadlockDetected or CustodyStatements.ChainBrokenSqlState or CustodyStatements.BatchSqlState)
        && refused.SqlState[..2] is not ("53" or "57" or "58")
        && !Conflicts(refused);

    /// <summary>The exception of its own that says the refusal, or none when the refusal has none and goes on as the database gave it.</summary>
    internal static Exception? Of(PostgresException refused) => refused.SqlState switch
    {
        CustodyStatements.ChainBrokenSqlState => new CustodyChainBrokenException(),
        CustodyStatements.EmptiedSqlState => new ItemEmptiedException(),
        CustodyStatements.BatchSqlState => new BatchNotOpenException(),
        CustodyStatements.WithoutEventSqlState when refused.TableName == "item_text" => new PseudonymizedRefusedException(),
        _ when IsCollision(refused) => new CustodyCollisionException(),
        _ => null,
    };

    private static bool IsCollision(PostgresException refused) =>
        refused is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: CustodyStatements.PreviousDigestConstraint or CustodyStatements.SequenceConstraint };
}
