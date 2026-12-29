using Core.Export;

namespace Core.Host.Releasing;

/// <summary>A set to be gathered: the campaign of the domain, what was asked and the selection that was approved.</summary>
internal sealed record ReleaseAsk(int Domain, long Campaign, ExportRequest Request, ExportSelection Asked)
{
    /// <summary>Whether no text is to be opened, for who needs only the places of the files.</summary>
    internal bool KeepsTextsClosed { get; init; }

    /// <summary>Which items, by code, have the maps of their names opened while the texts stay closed; none, unless told.</summary>
    internal Func<string, bool> OpensNamesOf { get; init; } = _ => false;
}
