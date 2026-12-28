using System.Security.Cryptography;
using System.Text;
using Core.Platform.Keys;

namespace Core.Persistence.Custody.Verification;

/// <summary>
/// What makes a seal one of this installation: the identifier the installation declares, which lives outside the database so that whoever changes the base does not change it, and a code
/// under a key of its own given by the master key, so that a seal made up by whoever only reads the chain is not taken for one it made.
/// </summary>
public sealed class SealIdentity
{
    private const string Purpose = "selo-da-cadeia";

    private readonly string installation;
    private readonly IMasterKeySource source;
    private readonly Func<MasterKeyReading, KeyDerivation> derivationOf;

    /// <summary>The identity reads the master key each time it is used and keeps none of it.</summary>
    /// <param name="installation">The identifier the installation declares.</param>
    /// <param name="source">Where the master key is read from.</param>
    /// <param name="derivationOf">The derivation over a reading that gave a key.</param>
    public SealIdentity(Guid installation, IMasterKeySource source, Func<MasterKeyReading, KeyDerivation> derivationOf)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(derivationOf);
        this.installation = installation.ToString();
        this.source = source;
        this.derivationOf = derivationOf;
    }

    /// <summary>The same seal, with the identifier of this installation and its code; with no master key to read, no seal is made.</summary>
    internal async Task<ChainSeal> SignAsync(ChainSeal seal, CancellationToken cancellationToken) =>
        seal.Signed(installation, await CodeOfAsync(seal, cancellationToken).ConfigureAwait(false));

    /// <summary>Why the seal is not one of this installation; null when it is, and for a seal from before the identifier, which says nothing of where it came from.</summary>
    internal async Task<SealOutcome?> RefusalOfAsync(ChainSeal seal, CancellationToken cancellationToken)
    {
        if (seal.Installation is null)
        {
            return null;
        }

        if (!string.Equals(seal.Installation, installation, StringComparison.Ordinal))
        {
            return SealOutcome.OtherInstallation;
        }

        var expected = await CodeOfAsync(seal, cancellationToken).ConfigureAwait(false);
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(seal.Code!)) ? null : SealOutcome.NotAuthentic;
    }

    private async Task<string> CodeOfAsync(ChainSeal seal, CancellationToken cancellationToken)
    {
        using var reading = await source.ReadAsync(cancellationToken).ConfigureAwait(false);
        return reading.Key is null
            ? throw new InvalidOperationException("The master key that signs the seal cannot be read now.", new IOException())
            : derivationOf(reading).Digest(Purpose, SealText.Claim(seal, installation));
    }
}
