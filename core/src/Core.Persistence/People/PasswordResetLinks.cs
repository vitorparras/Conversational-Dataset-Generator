using System.Buffers.Text;
using System.Security.Cryptography;
using Core.Persistence.Custody;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.People;

/// <summary>
/// The links that reset a password. Issuing one stops the password in force, tells the person how many sessions ended and records the act in the chain, in one transaction; the secret
/// leaves once, to the caller, and only its digest stays. A link defines the password of its person once, until its term, and only while it is the newest of the person: any other code,
/// used, expired, superseded or made up, gets the same answer. The person defines the password, so it is theirs in the chain and is never expired.
/// </summary>
public sealed class PasswordResetLinks
{
    private const int SecretBytes = 32;
    private const int CodeLength = 43;
    private const int StoppedSaltBytes = 16;
    private static readonly RetryPlan Retries = RetryPlan.Fixed(3, TimeSpan.FromMilliseconds(100));

    private readonly NpgsqlDataSource dataSource;
    private readonly PasswordDerivation derivation;
    private readonly TimeSpan lifetime;
    private readonly TimeProvider time;

    /// <summary>The links write through the data source of the application, derive with the derivation given, and last the lifetime given on the clock given.</summary>
    public PasswordResetLinks(NpgsqlDataSource dataSource, PasswordDerivation derivation, TimeSpan lifetime, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(derivation);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        this.derivation = derivation;
        this.lifetime = lifetime;
        this.time = time;
    }

    /// <summary>Issues a link for an active person; a refusal writes nothing and leaves the password in force.</summary>
    /// <param name="request">Whose password stops, by whom, how many sessions ended and the way the link goes.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<IssuedLink> IssueAsync(LinkRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var via = request.Via == LinkVia.Email ? "email" : "manual";
        var recorded = CustodyEvent.PasswordResetIssued(request.AuthorId, request.PersonId, request.SessionsEnded, via);
        var secret = RandomNumberGenerator.GetBytes(SecretBytes);
        var now = time.GetUtcNow();
        var statement = new PersonStatement(
            ResetLinkStatements.Issue,
            command =>
            {
                PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, request.PersonId);
                PersonQueries.AddActor(command, request.AuthorId);
                PersonQueries.Add(command, "salt", NpgsqlDbType.Bytea, RandomNumberGenerator.GetBytes(StoppedSaltBytes));
                PersonQueries.Add(command, "derived", NpgsqlDbType.Bytea, RandomNumberGenerator.GetBytes(SecretBytes));
                PersonQueries.Add(command, "digest", NpgsqlDbType.Bytea, SHA256.HashData(secret));
                PersonQueries.Add(command, "now", NpgsqlDbType.TimestampTz, now);
                PersonQueries.Add(command, "expires", NpgsqlDbType.TimestampTz, now + lifetime);
                PersonQueries.Add(command, "via", NpgsqlDbType.Text, via);
                PersonQueries.Add(command, "sessions", NpgsqlDbType.Integer, request.SessionsEnded);
            },
            CustodyStep.PasswordResetIssued,
            request.PersonId,
            recorded);
        var result = await PersonCredentials.WithoutRowAsync(() => dataSource.WriteChainedAsync(statement, recorded.Author, cancellationToken)).ConfigureAwait(false)
            ?? await dataSource.WhyNotWrittenAsync(request.PersonId, cancellationToken).ConfigureAwait(false);
        return new IssuedLink(result, result.Outcome == PersonOutcome.Done ? Base64Url.EncodeToString(secret) : null);
    }

    /// <summary>How long a link issued now counts.</summary>
    public TimeSpan Lifetime => lifetime;

    /// <summary>How many links were ever issued to the person, so that a page that asks for a reset knows whether another came after it was shown.</summary>
    /// <param name="personId">The person.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<long> IssuedOfAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(ResetLinkStatements.IssuedOf);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, personId);
            return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
        }
    }

    /// <summary>Whether the code is of a link that still defines a password, for the page that asks for the new one.</summary>
    /// <param name="code">The code the link carries, as it came.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<bool> CountsAsync(string? code, CancellationToken cancellationToken) =>
        Digest(code) is { } digest && await PersonOfAsync(digest, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>
    /// Defines the password of the person of the link and uses the link up, in one transaction; a code that does not count is <see cref="PersonOutcome.NotFound"/>, whatever the
    /// password, and a password outside the rule leaves the link as it was.
    /// </summary>
    /// <param name="code">The code the link carries, as it came.</param>
    /// <param name="password">The new password; it must follow <see cref="PasswordRule"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<PersonResult> DefineAsync(string? code, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (Digest(code) is not { } digest || await PersonOfAsync(digest, cancellationToken).ConfigureAwait(false) is null)
        {
            return PersonRefusals.LinkNotValid();
        }

        if (PasswordRule.Judge(password) is { } weak)
        {
            return weak;
        }

        var credential = derivation.Derive(password);
        return await ConflictRetry.RunAsync(() => DefiningAsync(digest, credential, cancellationToken), defined => defined.Outcome == PersonOutcome.ChainBusy, Retries, cancellationToken)
            .ConfigureAwait(false);
    }

    // Each attempt reads the link again, so one superseded by a newer reset while it defined gets the answer of any code that does not count.
    private async Task<PersonResult> DefiningAsync(byte[] digest, Credential credential, CancellationToken cancellationToken)
    {
        if (await PersonOfAsync(digest, cancellationToken).ConfigureAwait(false) is not { } personId)
        {
            return PersonRefusals.LinkNotValid();
        }

        var statement = new PersonStatement(
            ResetLinkStatements.Define,
            command =>
            {
                PersonCredentials.Bind(command, personId, credential);
                PersonQueries.Add(command, "digest", NpgsqlDbType.Bytea, digest);
                PersonQueries.Add(command, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
            },
            CustodyStep.PersonPasswordSet,
            personId);
        return await PersonCredentials.WithoutRowAsync(() => dataSource.WriteChainedAsync(statement, CustodyAuthor.Person(personId), cancellationToken)).ConfigureAwait(false)
            ?? PersonRefusals.LinkNotValid();
    }

    /// <summary>The digest of the secret the code carries; null for a code that cannot be one, which no link has.</summary>
    private static byte[]? Digest(string? code)
    {
        var secret = new byte[SecretBytes];
        return code is { Length: CodeLength } && Base64Url.TryDecodeFromChars(code, secret, out var written) && written == SecretBytes ? SHA256.HashData(secret) : null;
    }

    private async Task<long?> PersonOfAsync(byte[] digest, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(ResetLinkStatements.PersonOf);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "digest", NpgsqlDbType.Bytea, digest);
            PersonQueries.Add(command, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as long?;
        }
    }
}
