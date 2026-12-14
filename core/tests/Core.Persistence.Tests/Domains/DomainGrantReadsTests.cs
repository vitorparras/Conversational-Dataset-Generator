using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// The readings of the grants: the grants of a domain but the reader's, every grant of a person, how long ago an access of theirs was cut, the grant in force in a domain and the function
/// held there. Each reads a grant valid, one revoked and one from before grants declared a purpose, so that what may be null is read null and what is set is read as written.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantReadsTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const string Annotation = "Anotação";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task HistoryReadsEveryGrantOfTheDomainButTheReadersTheValidFirstEachAsWritten()
    {
        var (writing, domain) = await SceneAsync();
        var (reader, valid, revoked, legacy) = (await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync());
        _ = await writing.GrantAsync(reader.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(valid.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(revoked.Name, domain, GrantsDatabase.Terms(60), Token);
        _ = await writing.RevokeAsync(revoked.Name, domain, Token);
        await database.LegacyGrantAsync(legacy.Id, domain);

        var history = await (await database.ReadingAsync()).HistoryAsync(domain, reader.Id, Token);

        Assert.Equal(
            [
                (legacy.Name, PersonFunctions.Curation, false, (string?)null, (string?)null, false),
                (valid.Name, PersonFunctions.Curation, false, GrantsDatabase.Purpose, GrantsDatabase.Term, false),
                (revoked.Name, PersonFunctions.Curation, true, GrantsDatabase.Purpose, GrantsDatabase.Term, false),
            ],
            history.Select(grant => (grant.Person, grant.Function, grant.RevokedAt.HasValue, grant.Purpose, grant.TermReference, grant.Renewed)));
    }

    [DatabaseFact]
    public async Task GrantsOfAPersonAreTheirOwnInForceFirstEachAsWritten()
    {
        var (writing, valid) = await SceneAsync();
        var (revoked, legacy) = (await GrantsDatabase.NewDomainAsync(owner!), await GrantsDatabase.NewDomainAsync(owner!));
        var (person, other) = (await database.NewCuratorAsync(), await database.NewCuratorAsync());
        _ = await writing.GrantAsync(person.Name, valid, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(other.Name, valid, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(person.Name, revoked, GrantsDatabase.Terms(60), Token);
        _ = await writing.RevokeAsync(person.Name, revoked, Token);
        await database.LegacyGrantAsync(person.Id, legacy);

        var grants = await (await database.ReadingAsync()).OfPersonAsync(person.Id, Token);

        Assert.Equal(
            [
                (legacy, PersonFunctions.Curation, false, (string?)null, (string?)null, false),
                (valid, PersonFunctions.Curation, false, GrantsDatabase.Purpose, GrantsDatabase.Term, false),
                (revoked, PersonFunctions.Curation, true, GrantsDatabase.Purpose, GrantsDatabase.Term, false),
            ],
            grants.Select(grant => (grant.Domain, grant.Function, grant.RevokedAt.HasValue, grant.Purpose, grant.TermReference, grant.Expired)));
    }

    [DatabaseFact]
    public async Task RevocationThatCutTheAccessIsReadAsTheTimeSinceIt()
    {
        var (writing, domain) = await SceneAsync();
        var person = await database.NewCuratorAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.RevokeAsync(person.Name, domain, Token);

        var inForce = await (await database.ReadingAsync()).InForceAsync(person.Id, Token);

        Assert.Empty(inForce.Domains);
        Assert.InRange(inForce.SinceLastCut!.Value, TimeSpan.Zero, TimeSpan.FromHours(1));
    }

    [DatabaseFact]
    [SuppressMessage("Security", "CA2100", Justification = "The statement is the constant the registry hands over, never input.")]
    public async Task GrantInForceInADomainIsItsNumberAndNoneWhereThePersonHasNoGrant()
    {
        var (writing, domain) = await SceneAsync();
        var elsewhere = await GrantsDatabase.NewDomainAsync(owner!);
        var person = await database.NewCuratorAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        var grant = long.Parse(await OwnerTextAsync("SELECT id::text FROM public.domain_grant WHERE person_id = @value", person.Id), CultureInfo.InvariantCulture);
        await using var connection = await owner!.OpenConnectionAsync(Token);

        (long?, long?) found = (
            await DomainGrantRegistry.InForceAsync(sql => new NpgsqlCommand(sql, connection), person.Id, await IdOfAsync(domain), Token),
            await DomainGrantRegistry.InForceAsync(sql => new NpgsqlCommand(sql, connection), person.Id, await IdOfAsync(elsewhere), Token));

        Assert.Equal(((long?)grant, (long?)null), found);
    }

    [DatabaseFact]
    public async Task CurationCountsOnlyInTheDomainWhereAGrantOfCurationIsValid()
    {
        var (writing, domain) = await SceneAsync();
        var elsewhere = await GrantsDatabase.NewDomainAsync(owner!);
        var (curator, annotator) = (await database.NewCuratorAsync(), await database.NewCuratorAsync());
        _ = await writing.GrantAsync(curator.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(annotator.Name, domain, new DomainGrantTerms(GrantsDatabase.Today(30), GrantsDatabase.Purpose, GrantsDatabase.Term, Annotation), Token);
        var (here, there) = (await IdOfAsync(domain), await IdOfAsync(elsewhere));
        await using var connection = await owner!.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        var scope = new CustodyScope(connection, transaction);

        bool[] curation =
        [
            await DomainFunction.IsCurationAsync(scope, curator.Id, here, Token),
            await DomainFunction.IsCurationAsync(scope, curator.Id, there, Token),
            await DomainFunction.IsCurationAsync(scope, annotator.Id, here, Token),
        ];

        Assert.Equal([true, false, false], curation);
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private async Task<int> IdOfAsync(string domain) =>
        int.Parse(await OwnerTextAsync("SELECT id::text FROM public.domain WHERE name = @value", domain), CultureInfo.InvariantCulture);

    private async Task<string> OwnerTextAsync(string statement, object value)
    {
        await using var command = owner!.CreateCommand(statement);
        _ = command.Parameters.AddWithValue("value", value);
        return (string)(await command.ExecuteScalarAsync(Token))!;
    }

    /// <summary>The registry over the owner's role, which grants by the command, and a domain.</summary>
    private async Task<(DomainGrantRegistry Writing, string Domain)> SceneAsync()
    {
        owner ??= await database.OwnerAsync();
        return (new DomainGrantRegistry(owner), await GrantsDatabase.NewDomainAsync(owner));
    }
}
