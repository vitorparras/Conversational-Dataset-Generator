using Core.Export;

namespace Core.Host.Releasing;

/// <summary>A set to be gathered: the campaign of the domain, what was asked and the selection that was approved.</summary>
internal sealed record ReleaseAsk(int Domain, long Campaign, ExportRequest Request, ExportSelection Asked);
