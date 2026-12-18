namespace Core.Agreement;

/// <summary>The agreement on the stretch marked, whatever the category given to it.</summary>
/// <param name="Base">The items measured and the ones left out; those left with fewer than two spans that still describe the text are in it, and not in the agreement.</param>
/// <param name="Tolerance">How many code points apart each limit may be and still agree.</param>
/// <param name="Observed">The agreement among the spans that still describe the text.</param>
/// <param name="Stale">The annotations of the base left out, for a span whose text changed.</param>
public sealed record BoundaryAgreement(AgreementBase Base, int Tolerance, ObservedAgreement Observed, int Stale);
