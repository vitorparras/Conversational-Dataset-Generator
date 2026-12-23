using Core.Persistence.Content.Measuring;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign put beside a measurement needs the measurement.</summary>
public sealed class NumberedCampaignTests
{
    [Fact]
    public void MeasurementMissingIsRefusedByName()
    {
        var campaign = new NumberedCampaign(1, 1)
        {
            DomainId = 1,
            TaxonomyVersion = "ensaio-1",
            Unit = "comment",
            Credit = "zqx-credito",
            Distance = "zqx-distancia",
            Suggestion = false,
        };

        Assert.Equal("like", Assert.Throws<ArgumentNullException>(() => campaign.MeasuredLike(null!)).ParamName);
    }
}
