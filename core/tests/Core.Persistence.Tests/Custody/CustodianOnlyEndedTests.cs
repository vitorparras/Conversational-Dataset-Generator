using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The row of a custodian, once written, only ends (#1261): its end is written once, on a holder in force, and changes nothing else of it; any other change is refused by the table,
/// even to the owner, and leaves the row as it was.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodianOnlyEndedTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const string Refusal = "a custodian is only ended, once, and never changed after";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Each change of a holder in force the table refuses: one that does not end it, and the end beside a change of each other column.</summary>
    public static TheoryData<string> ChangesOtherThanTheEnd =>
    [
        "since = since - interval '1 day'",
        "ended_at = now(), id = DEFAULT",
        "ended_at = now(), role = 'database'",
        "ended_at = now(), person_id = {other}",
        "ended_at = now(), since = since - interval '1 day'",
    ];

    [DatabaseTheory]
    [MemberData(nameof(ChangesOtherThanTheEnd))]
    public async Task AHolderInForceIsOnlyEnded(string change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var (holder, _) = await database.NewCuratorAsync();
        var (other, _) = await database.NewCuratorAsync();
        Assert.Equal(CustodianOutcome.Declared, await (await RegistryAsync()).DeclareAsync(CustodianRole.Key, holder, Token));
        var before = await RowAsync(holder);

        var refused = await database.RefusedToOwnerAsync(
            $"UPDATE public.custodian SET {change.Replace("{other}", other.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} WHERE person_id = {holder}");

        Assert.Equal((PostgresErrorCodes.RestrictViolation, Refusal), (refused.SqlState, refused.MessageText));
        Assert.Equal(before, await RowAsync(holder));
    }

    [DatabaseFact]
    public async Task AnEndedHolderIsNeitherEndedAgainNorReopened()
    {
        var registry = await RegistryAsync();
        var (previous, _) = await database.NewCuratorAsync();
        var (next, _) = await database.NewCuratorAsync();
        _ = await registry.DeclareAsync(CustodianRole.Key, previous, Token);
        _ = await registry.DeclareAsync(CustodianRole.Key, next, Token);
        var before = await RowAsync(previous);

        PostgresException[] refused =
        [
            await database.RefusedToOwnerAsync($"UPDATE public.custodian SET ended_at = now() WHERE person_id = {previous}"),
            await database.RefusedToOwnerAsync($"UPDATE public.custodian SET ended_at = NULL WHERE person_id = {previous}"),
        ];

        Assert.All(refused, refusal => Assert.Equal((PostgresErrorCodes.RestrictViolation, Refusal), (refusal.SqlState, refusal.MessageText)));
        Assert.Equal(before, await RowAsync(previous));
    }

    [DatabaseFact]
    public async Task TheEndAloneOfAHolderInForceIsWritten()
    {
        var (holder, _) = await database.NewCuratorAsync();
        _ = await (await RegistryAsync()).DeclareAsync(CustodianRole.Database, holder, Token);

        var ended = await database.TextAsync(
            $"WITH ended AS (UPDATE public.custodian SET ended_at = now() WHERE person_id = {holder} RETURNING ended_at IS NOT NULL AS done) SELECT string_agg(done::text, ',') FROM ended");

        Assert.Equal("true", ended);
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private Task<string> RowAsync(long person) =>
        database.TextAsync($"SELECT string_agg(concat_ws('|', id, role, person_id, since, ended_at), ',') FROM public.custodian WHERE person_id = {person}");

    private async Task<CustodianRegistry> RegistryAsync()
    {
        owner ??= await database.OwnerAsync();
        return new CustodianRegistry(owner);
    }
}
