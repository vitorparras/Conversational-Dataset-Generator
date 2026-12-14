namespace Core.Annotation;

/// <summary>
/// The label as it is written: the categories in the order of the version, the principal and whether the tie derived it, the value of each axis as axis/value in the order of the
/// version; or, undecided, only the reason.
/// </summary>
/// <param name="Categories">The categories, in the order of the version; none when undecided.</param>
/// <param name="Principal">The principal; none when undecided.</param>
/// <param name="PrincipalDerived">Whether the tie derived the principal; none when undecided.</param>
/// <param name="AxisValues">Each axis with its value, as axis/value; none when undecided or with no axis.</param>
/// <param name="UndecidedReason">The reason for not deciding; none when decided.</param>
public sealed record AnnotationLabel(
    IReadOnlyList<string> Categories, string? Principal, bool? PrincipalDerived, IReadOnlyList<string> AxisValues, string? UndecidedReason);
