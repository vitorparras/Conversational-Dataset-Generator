using Core.Export;

namespace Core.Host.Releasing;

/// <summary>What the installation declares of every set it lets out.</summary>
/// <param name="Conditions">The conditions the installation knows, the strictest first.</param>
/// <param name="Floors">The limits of sufficiency of a domain, by its name.</param>
/// <param name="LegalBasis">The legal basis, printed as it is.</param>
/// <param name="CoreVersion">The version of the program.</param>
/// <param name="SealWords">What the seal of the chain protects, without a moment.</param>
internal sealed record ReleaseTerms(IReadOnlyList<string> Conditions, Func<string, ExportFloors> Floors, string LegalBasis, string CoreVersion, string SealWords);
