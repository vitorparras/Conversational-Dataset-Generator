using Core.Export;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>Says at which check of the production each refusal of the set stops it.</summary>
internal static class ReleaseProductionChecks
{
    internal static ExportRunCheck Of(ExportRefusalKind kind) => kind switch
    {
        ExportRefusalKind.WithoutOpinion or ExportRefusalKind.OutdatedOpinion or ExportRefusalKind.NotReady => ExportRunCheck.Opinion,
        ExportRefusalKind.OpenReport or ExportRefusalKind.HeldText => ExportRunCheck.Reports,
        ExportRefusalKind.ForeignLabel or ExportRefusalKind.MixedVersions or ExportRefusalKind.VersionWithoutText => ExportRunCheck.Labels,
        ExportRefusalKind.ConditionNotCovered => ExportRunCheck.Condition,
        ExportRefusalKind.FloorNotDeclared or ExportRefusalKind.TooFewItems or ExportRefusalKind.TooFewInCategory or ExportRefusalKind.TooUneven => ExportRunCheck.Floors,
        ExportRefusalKind.ShiftNotDrawn or ExportRefusalKind.ShiftLost or ExportRefusalKind.ShiftUnread => ExportRunCheck.Shift,
        ExportRefusalKind.StepWithoutACase => ExportRunCheck.Cases,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A refusal no check stops at.")
    };

    /// <summary>The refusal of the first check that refuses; none when nothing does.</summary>
    internal static ExportRefusalKind? First(IReadOnlyList<ExportRefusal> refusals) => refusals.MinBy(refusal => Of(refusal.Kind))?.Kind;
}
