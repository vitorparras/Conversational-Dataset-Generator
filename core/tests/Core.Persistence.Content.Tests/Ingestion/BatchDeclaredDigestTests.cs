using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The digest the origin informed is kept with the receipt of the batch, with its algorithm, as informed (issue 1119): MD5 or SHA-1, both or none, only with a submission,
/// and never changed; a batch opened without one keeps none.
/// </summary>
public sealed class BatchDeclaredDigestTests
{
    private const string Hex32 = "0123456789abcdef0123456789abcdef";
    private const string Hex40 = "0123456789abcdef0123456789abcdef01234567";
    private const string Hex64 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Insert =
        "INSERT INTO content.ingestion_batch (domain_id, opened_by, condition, submission, received_bytes, received_digest, origin_state, declared_digest_algorithm, declared_digest) "
        + "VALUES (1, 1, 'restrita', @s, CASE WHEN @s::text IS NULL THEN NULL ELSE 1 END, CASE WHEN @s::text IS NULL THEN NULL ELSE '" + Hex64 + "' END, "
        + "CASE WHEN @s::text IS NULL THEN NULL ELSE 'unknown' END, @a, @d)";

    [DatabaseTheory]
    [InlineData("md5", Hex32)]
    [InlineData("sha1", Hex40)]
    public async Task DeclaredDigestIsKeptWithItsAlgorithmInTheReceiptOfTheBatch(string algorithm, string digest)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var receipt = new SubmissionReceipt(Hex32, 1234, Hex64) { Declared = new DeclaredDigest(algorithm, digest) };

        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(1, 1, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)), TestContext.Current.CancellationToken);
        var entry = await new BatchRegister(world.DataSource).ReadAsync([1], opened.BatchId!.Value, TestContext.Current.CancellationToken);

        Assert.Equal(new DeclaredDigest(algorithm, digest), entry!.Receipt!.Declared);
    }

    [DatabaseFact]
    public async Task ReceiptWithNoDeclaredDigestKeepsNone()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var receipt = new SubmissionReceipt(Hex32, 1234, Hex64);

        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(1, 1, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)), TestContext.Current.CancellationToken);
        var entry = await new BatchRegister(world.DataSource).ReadAsync([1], opened.BatchId!.Value, TestContext.Current.CancellationToken);

        Assert.Equal((receipt, (DeclaredDigest?)null), (entry!.Receipt, entry.Receipt!.Declared));
    }

    [DatabaseTheory]
    [InlineData(Hex32, "md5", Hex40)]
    [InlineData(Hex32, "sha1", Hex32)]
    [InlineData(Hex32, "sha256", Hex64)]
    [InlineData(Hex32, "md5", "0123456789ABCDEF0123456789ABCDEF")]
    [InlineData(Hex32, "md5", null)]
    [InlineData(Hex32, null, Hex32)]
    [InlineData(null, "md5", Hex32)]
    public async Task DeclaredDigestThatIsNotWholeOrNotInTheShapeOfItsAlgorithmIsRefusedByTheTable(string? submission, string? algorithm, string? digest)
    {
        await using var world = await IngestionWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => world.OwnerInDomainAsync(
                1,
                Insert,
                ("s", (object?)submission ?? DBNull.Value),
                ("a", (object?)algorithm ?? DBNull.Value),
                ("d", (object?)digest ?? DBNull.Value)));

        Assert.Equal(("ingestion_batch_declared_digest", PostgresErrorCodes.CheckViolation), (refused.ConstraintName, refused.SqlState));
    }

    [DatabaseFact]
    public async Task DeclaredDigestNeverChangesAfterTheOpeningNotEvenForTheOwnerOrAReplicaSession()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var receipt = new SubmissionReceipt(Hex32, 5, Hex64) { Declared = new DeclaredDigest("md5", Hex32) };
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(1, 1, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)), TestContext.Current.CancellationToken);
        await world.Database.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_change_needs_event");
        const string Change = "UPDATE content.ingestion_batch SET declared_digest_algorithm = 'sha1', declared_digest = '" + Hex40 + "' WHERE id = @id";

        var byOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, Change, ("id", opened.BatchId!.Value)));
        var asReplica = await Assert.ThrowsAsync<PostgresException>(() => AsReplicaAsync(world, Change, opened.BatchId!.Value));

        Assert.Equal(("CE006", "CE006"), (byOwner.SqlState, asReplica.SqlState));
    }

    [DatabaseFact]
    public async Task TheTriggerThatKeepsTheDeclaredDigestFiresEvenWhereOrdinaryTriggersAreSkipped()
    {
        await using var world = await IngestionWorld.CreateAsync();

        Assert.Equal("A", await world.ScalarAsync("SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'batch_declared_digest_is_never_changed'") as string);
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the tests, never input.")]
    private static async Task<object?> AsReplicaAsync(ContentWorld world, string statement, long id)
    {
        await using var connection = await Sql.OpenAsync(world.Database.SuperuserConnectionString);
        await using var replica = new NpgsqlCommand("SET session_replication_role = replica", connection);
        _ = await replica.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        _ = command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
