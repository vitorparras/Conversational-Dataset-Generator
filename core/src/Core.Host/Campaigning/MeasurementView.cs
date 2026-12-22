using Core.Annotation;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Campaigning;

/// <summary>What the screens of the agreement draw.</summary>
/// <param name="Campaign">The campaign measured.</param>
/// <param name="Told">Its measurements, the last first.</param>
/// <param name="Reliable">The items from which a result is reliable in the domain.</param>
public sealed record MeasurementView(NumberedCampaign Campaign, IReadOnlyList<ToldMeasurement> Told, int Reliable)
{
    /// <summary>The campaign the domain opened before it, if any.</summary>
    internal NumberedCampaign? Before { get; init; }

    /// <summary>The items read more than once the progress is telling, for a campaign never measured; none when it tells no such count.</summary>
    internal long? ReadTwice { get; init; }

    /// <summary>The taxonomy in force, which gives the codes their captions.</summary>
    internal Taxonomy? InForce { get; init; }
}
