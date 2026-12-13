using System.Buffers.Text;
using System.Data;
using System.Security.Cryptography;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Persistence.Tests.People;

/// <summary>
/// The person defines the password through the link, against a real server: the database keeps only the digest of the secret, the link defines once, within its term and only while
/// it is the newest of the person, and every code that defines nothing gets the same answer; the password so defined is the person's in the chain and is not expired.
/// </summary>
[Trait("Category", "Database")]
public sealed class PasswordResetLinksTests : IClassFixture<PeopleDatabase>
{
    private const string Fresh = "ZQX-SENHA-6001-NOVA";
    private const string Other = "ZQX-SENHA-6002-OUTRA";
    private const int Factor = 2;

    private readonly PeopleDatabase database;
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));

    public PasswordResetLinksTests(PeopleDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task LinkKeepsOnlyTheDigest()
    {
        var (person, code) = await IssuedAsync();

        var digest = Convert.ToHexStringLower(SHA256.HashData(Base64Url.DecodeFromChars(code)));
        var secret = Convert.ToHexStringLower(Base64Url.DecodeFromChars(code));
        var row = await database.TextAsync($"SELECT pg_catalog.to_jsonb(l)::text FROM public.password_reset_link l WHERE person_id = {person}");
        var chain = await database.TextAsync("SELECT coalesce(string_agg(pg_catalog.to_jsonb(e)::text, ''), '') FROM public.custody_event e");

        Assert.Contains(digest, row, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, row + chain, StringComparison.Ordinal);
        Assert.DoesNotContain(code, row + chain, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TheLinkDefinesThePasswordThePersonChoseAndItIsNotExpired()
    {
        var (person, code) = await IssuedAsync();
        var credentials = await database.CredentialsAsync(Factor);

        var defined = await (await LinksAsync()).DefineAsync(code, Fresh, Token);

        Assert.Equal(PersonOutcome.Done, defined.Outcome);
        Assert.Equal(PasswordOutcome.Accepted, await credentials.VerifyAsync(person, Fresh, Token));
        Assert.False(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task LinkDefinesOnce()
    {
        var (person, code) = await IssuedAsync();
        var links = await LinksAsync();
        _ = await links.DefineAsync(code, Fresh, Token);

        var again = await links.DefineAsync(code, Other, Token);

        AssertUniform(again);
        Assert.False(await links.CountsAsync(code, Token));
        Assert.Equal(PasswordOutcome.Accepted, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Fresh, Token));
    }

    [DatabaseFact]
    public async Task OnlyTheNewestLinkDefines()
    {
        var (person, admin) = await PeopleAsync();
        var links = await LinksAsync();
        var older = (await links.IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token)).Code;
        var newer = (await links.IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token)).Code;

        AssertUniform(await links.DefineAsync(older, Fresh, Token));
        Assert.Equal(PersonOutcome.Done, (await links.DefineAsync(newer, Fresh, Token)).Outcome);
    }

    [DatabaseFact]
    public async Task AnExpiredLinkDefinesNothing()
    {
        var (_, code) = await IssuedAsync();
        clock.Advance(TimeSpan.FromHours(1));

        AssertUniform(await (await LinksAsync()).DefineAsync(code, Fresh, Token));
    }

    [DatabaseFact]
    public async Task ALinkOfADeactivatedPersonDefinesNothing()
    {
        var (person, code) = await IssuedAsync();
        _ = await (await database.RegistryAsync()).DeactivateAsync(person, CustodyAuthor.System, Token);

        AssertUniform(await (await LinksAsync()).DefineAsync(code, Fresh, Token));
    }

    [DatabaseFact]
    public async Task ACodeMadeUpOrMalformedGetsTheSameAnswer()
    {
        var links = await LinksAsync();

        AssertUniform(await links.DefineAsync(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)), Fresh, Token));
        AssertUniform(await links.DefineAsync("zqx-nao-e-codigo", Fresh, Token));
        AssertUniform(await links.DefineAsync(null, Fresh, Token));
    }

    [DatabaseFact]
    public async Task AWeakPasswordIsRefusedAndLeavesTheLinkUnused()
    {
        var (_, code) = await IssuedAsync();
        var links = await LinksAsync();

        var weak = await links.DefineAsync(code, "curta", Token);

        Assert.Equal(PersonOutcome.PasswordInvalid, weak.Outcome);
        Assert.True(await links.CountsAsync(code, Token));
    }

    [DatabaseFact]
    public async Task IssueAndPasswordDefinitionGoToTheChain()
    {
        var (person, admin) = await PeopleAsync();
        var links = await LinksAsync();
        var code = (await links.IssueAsync(new LinkRequest(person, admin, 1, LinkVia.Manual), Token)).Code;

        _ = await links.DefineAsync(code, Fresh, Token);

        Assert.Equal(
            $"password_reset_issued|{admin};person_password_set|{person}",
            await database.TextAsync(
                $"SELECT string_agg(concat_ws('|', step, actor_person_id), ';' ORDER BY sequence) FROM public.custody_event WHERE item_id = {person} AND step IN ('password_reset_issued', 'person_password_set')"));
    }

    [DatabaseFact]
    public async Task ALinkSupersededWhileItDefinesSetsNoPassword()
    {
        var (person, code) = await IssuedAsync();
        var (admin, links) = ((await PeopleAsync()).Admin, await LinksAsync());
        var newer = RandomNumberGenerator.GetBytes(32);

        // A newer issue holds the credential of the person, uncommitted, while the older link defines: the definition waits, and when the issue commits it sets nothing.
        await using var connection = await (await database.ApplicationAsync()).OpenConnectionAsync(Token);
        await using var issue = await connection.BeginTransactionAsync(IsolationLevel.Serializable, Token);
        await using (var command = new NpgsqlCommand(ResetLinkStatements.Issue, connection, issue))
        {
            BindIssue(command, person, admin, newer);
            Assert.Equal(person, (long)(await command.ExecuteScalarAsync(Token))!);
        }

        var defining = links.DefineAsync(code, Fresh, Token);
        await database.WaitOnALockAsync();
        await issue.CommitAsync(Token);
        var defined = await defining;

        Assert.NotEqual(PersonOutcome.Done, defined.Outcome);
        Assert.NotEqual(PasswordOutcome.Accepted, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Fresh, Token));
        AssertUniform(await links.DefineAsync(code, Other, Token));
        Assert.Equal(PersonOutcome.Done, (await links.DefineAsync(Base64Url.EncodeToString(newer), Other, Token)).Outcome);
        Assert.Equal(PasswordOutcome.Accepted, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Other, Token));
    }

    [DatabaseFact]
    public async Task TwoDefinitionsAtOnceOfOneLinkSetOnePassword()
    {
        var (person, code) = await IssuedAsync();
        var links = await LinksAsync();

        var both = await Task.WhenAll(links.DefineAsync(code, Fresh, Token), links.DefineAsync(code, Other, Token));
        var credentials = await database.CredentialsAsync(Factor);
        var accepted = new[] { Fresh, Other }.Where((password, at) => both[at].Outcome == PersonOutcome.Done).ToList();

        Assert.Single(accepted);
        Assert.Equal(PasswordOutcome.Accepted, await credentials.VerifyAsync(person, accepted[0], Token));
        Assert.NotEqual(PasswordOutcome.Accepted, await credentials.VerifyAsync(person, accepted[0] == Fresh ? Other : Fresh, Token));
    }

    // The parameters of the issue as the store binds them, for a link whose secret the test keeps.
    private void BindIssue(NpgsqlCommand command, long person, long admin, byte[] secret)
    {
        var now = clock.GetUtcNow();
        _ = command.Parameters.AddWithValue("id", person);
        _ = command.Parameters.AddWithValue("actor", admin);
        _ = command.Parameters.AddWithValue("salt", RandomNumberGenerator.GetBytes(16));
        _ = command.Parameters.AddWithValue("derived", RandomNumberGenerator.GetBytes(32));
        _ = command.Parameters.AddWithValue("digest", SHA256.HashData(secret));
        _ = command.Parameters.AddWithValue("now", now);
        _ = command.Parameters.AddWithValue("expires", now.AddHours(1));
        _ = command.Parameters.AddWithValue("via", "manual");
        _ = command.Parameters.AddWithValue("sessions", 0);
    }

    private static void AssertUniform(PersonResult result) =>
        Assert.Equal((PersonOutcome.NotFound, "O link não vale."), (result.Outcome, result.Refusal));

    private Task<PasswordResetLinks> LinksAsync() => database.LinksAsync(Factor, clock);

    private async Task<(long Person, string Code)> IssuedAsync()
    {
        var (person, admin) = await PeopleAsync();
        var issued = await (await LinksAsync()).IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token);
        return (person, issued.Code!);
    }

    private async Task<(long Person, long Admin)> PeopleAsync() => (await database.NewPersonAsync(), await database.NewPersonAsync());
}
