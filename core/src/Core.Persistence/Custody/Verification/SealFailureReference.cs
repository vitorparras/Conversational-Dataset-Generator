namespace Core.Persistence.Custody.Verification;

/// <summary>
/// How the event of a verification says that the seal of this installation did not hold: the reference ends in <c>seal/count-below</c> or <c>seal/digest-differs</c>, after who asked when
/// someone did. The links held, so the event points at none.
/// </summary>
internal static class SealFailureReference
{
    private const string Prefix = "seal/";

    private static readonly Dictionary<SealOutcome, string> Names = new()
    {
        [SealOutcome.CountBelowSealed] = "count-below",
        [SealOutcome.DigestDiffers] = "digest-differs",
    };

    /// <summary>The reference for the motive, after the reference of who asked when there is one.</summary>
    internal static string Of(string? requester, SealOutcome motive) => requester is null ? Prefix + Names[motive] : $"{requester}/{Prefix}{Names[motive]}";

    /// <summary>The motive a reference names; null when it names none.</summary>
    internal static SealOutcome? From(string? reference) =>
        reference is null ? null : Names.Where(name => reference.EndsWith(Prefix + name.Value, StringComparison.Ordinal)).Select(name => (SealOutcome?)name.Key).FirstOrDefault();
}
