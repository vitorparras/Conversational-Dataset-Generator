using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Content.Writing;

/// <summary>What the writer does with a refusal of the database: write everything again, or say it with the exception of its own.</summary>
internal static class WriteRefusals
{
    /// <summary>
    /// Whether the attempt is written again, before the last one: the database serialized it behind another writing, or the event of the clearance met another writing at the same link of
    /// the chain; the attempt that follows sees what the other committed, and writes everything again after it.
    /// </summary>
    internal static bool Retries(PostgresException refused, (int Attempt, int Attempts) at) =>
        at.Attempt < at.Attempts && (refused.SqlState == PostgresErrorCodes.SerializationFailure || IsCollision(refused));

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
        refused.SqlState == PostgresErrorCodes.UniqueViolation && refused.ConstraintName == CustodyStatements.PreviousDigestConstraint;
}
