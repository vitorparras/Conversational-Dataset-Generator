using System.Globalization;

namespace Core.Persistence.Custody.Verification;

/// <summary>
/// Watches the events go by for the one at the sequence a seal counts, and keeps nothing but its digest, recomputed here and not read from the column that holds it, and whether a restoration
/// recorded after the seal was made put back a copy that ended before what the seal counts.
/// </summary>
internal sealed class SealWitness
{
    private const string CopyTip = "before=";
    private static readonly DateTimeOffset ServerEpoch = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string Restored = CustodyNames.Of(CustodyStep.Restored);

    private string? found;
    private bool restoredAfter;

    /// <summary>The seal the chain is compared with.</summary>
    internal required ChainSeal Sealed { get; init; }

    /// <summary>Why the seal is not one of this installation, which is then the answer whatever the chain has; null when nothing says so.</summary>
    internal SealOutcome? Refused { get; init; }

    /// <summary>Whether the origin of the seal was to be told and the seal does not say it.</summary>
    internal bool OriginUnknown { get; init; }

    /// <summary>Whether the seal is one this installation made, with its identifier and its code, so that a chain that does not hold it fails.</summary>
    internal bool Own { get; init; }

    /// <summary>
    /// The digest kept is the one the event deserves given the digest before it, so that an event altered without touching its column of digest is not the sealed one: the column
    /// is what an alteration of the base would leave in place, and the verification must not ask it whether it is right.
    /// </summary>
    internal void Accept(StoredEvent stored, ReadOnlySpan<byte> previous)
    {
        if (stored.Sequence == Sealed.Events && found is null)
        {
            found = Convert.ToHexStringLower(ChainDigest.Of(stored, previous));
        }

        restoredAfter |= stored.Step == Restored && Explains(stored);
    }

    internal SealComparison Compare()
    {
        var seen = found ?? (Sealed.Events == 0 ? Convert.ToHexStringLower(ChainDigest.Origin()) : null);
        var outcome = seen switch
        {
            null => SealOutcome.CountBelowSealed,
            _ when string.Equals(seen, Sealed.Digest, StringComparison.Ordinal) => SealOutcome.Holds,
            _ => SealOutcome.DigestDiffers,
        };
        var missed = Own && outcome != SealOutcome.Holds;
        return new SealComparison
        {
            Sealed = Sealed,
            Outcome = Refused ?? outcome,
            OriginUnknown = OriginUnknown,
            Fails = missed && !restoredAfter,
            BeforeRestoration = missed && restoredAfter,
        };
    }

    // The seal made before the restoration counts what the copy never had; its moment is cut to the second, so only a restoration past that second is surely after it.
    private bool Explains(StoredEvent restored) =>
        (Sealed.SealedAt.AddSeconds(1) - ServerEpoch).Ticks / TimeSpan.TicksPerMicrosecond <= restored.OccurredAtMicroseconds && Sealed.Events > TipOfTheCopy(restored.Reference);

    private static long TipOfTheCopy(string? reference) =>
        Array.Find(reference?.Split(';') ?? [], piece => piece.StartsWith(CopyTip, StringComparison.Ordinal)) is { } tip
        && long.TryParse(tip.AsSpan(CopyTip.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
            ? sequence
            : long.MaxValue;
}
