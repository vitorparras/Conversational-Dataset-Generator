using System.Security.Cryptography;
using System.Text;
using Core.Persistence.People;

namespace Core.Host.Operators;

/// <summary>
/// The way to make the first person of the installation without a command (issue 759): open only while the registry has nobody, and only to whoever has the code of this start.
/// The code lives in memory alone, is worth one registration and is never written to the database nor given back.
/// </summary>
internal sealed class FirstPersonOffer(OperatorAdministration? people, string code)
{
    /// <summary>What the code is made of: no letter or digit that is read as another.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private const int CodeLength = 20;

    private string? valid = code;

    /// <summary>A code nobody can guess, for one start of the host.</summary>
    internal static string NewCode() => RandomNumberGenerator.GetString(Alphabet, CodeLength);

    /// <summary>Whether the first person can still be made here.</summary>
    internal async Task<bool> OpenAsync(CancellationToken cancellationToken) =>
        people is not null && valid is not null && await people.Registry.IsEmptyAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Makes the first person for whoever typed the code; null when the code is another, and a refusal spends no code and writes nothing.</summary>
    internal async Task<PersonResult?> CreateAsync(string typed, string name, string password, CancellationToken cancellationToken)
    {
        if (people is null || valid is not { } expected || !Matches(typed, expected))
        {
            return null;
        }

        var made = await people.Credentials.CreateFirstAsync(name, password, cancellationToken).ConfigureAwait(false);
        valid = made.Outcome == PersonOutcome.Done ? null : valid;
        return made;
    }

    private static bool Matches(string typed, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(typed.Trim().ToUpperInvariant()), Encoding.UTF8.GetBytes(expected));
}
