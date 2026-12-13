using Core.Persistence.Domains;
using Core.Platform.Startup;

namespace Core.Host;

/// <summary>Checks that every domain of the database has the limit of its small slice declared: a domain without one would show its counts with no limit, so the start refuses it and names it.</summary>
internal sealed class SmallSliceLimitCheck : IStartupCheck
{
    private readonly DomainListing domains;
    private readonly IReadOnlyDictionary<string, int> limits;

    /// <summary>The check over the domains the database holds and the limits the configuration declares.</summary>
    internal SmallSliceLimitCheck(DomainListing domains, IReadOnlyDictionary<string, int> limits)
    {
        this.domains = domains;
        this.limits = limits;
    }

    /// <inheritdoc />
    public string Name => "SmallSliceLimits";

    /// <inheritdoc />
    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var listed = await domains.ListAsync(cancellationToken).ConfigureAwait(false);
        var missing = MetricsConfiguration.Missing(listed.Select(domain => domain.Name), limits);
        return missing.Count == 0
            ? CheckResult.Passed(Name, "todo domínio do banco tem o limite do recorte pequeno declarado", MetricsConfiguration.SmallSliceLimitsPath)
            : CheckResult.Failed(
                Name, $"domínio sem limite do recorte pequeno declarado: {string.Join(", ", missing)}; acrescente nome=limite para cada um", MetricsConfiguration.SmallSliceLimitsPath);
    }
}
