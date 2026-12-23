using Core.Persistence.Content.Campaigning;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>When a divergence nobody resolved keeps a campaign from its end: only in one that does not end on a day, by the count of now while it is open and by what was written once it is closed.</summary>
public sealed class CampaignHeldTests
{
    private static readonly DateTimeOffset Moment = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, true)]
    [InlineData(0, true, false)]
    public void OpenCampaignIsHeldByWhatIsInDivergenceNow(int inDivergence, bool divergedAtClosing, bool held) =>
        Assert.Equal(held, Of(inDivergence, divergedAtClosing).HeldByDivergence);

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(0, true, true)]
    public void ClosedCampaignIsHeldByWhatWasInDivergenceAtItsClosing(int inDivergence, bool divergedAtClosing, bool held) =>
        Assert.Equal(held, (Of(inDivergence, divergedAtClosing) with { ClosedAt = Moment }).HeldByDivergence);

    [Fact]
    public void CampaignThatEndsOnADayIsNeverHeld()
    {
        var onADay = Of(1, divergedAtClosing: true) with { Declared = new CampaignDeclaration { StopOn = new DateOnly(2026, 1, 9) } };

        Assert.Equal((false, false), (onADay.HeldByDivergence, (onADay with { ClosedAt = Moment }).HeldByDivergence));
    }

    private static Campaign Of(int inDivergence, bool divergedAtClosing) =>
        new(1, 1, "zqx-1", new CampaignDeclaration()) { OpenedAt = Moment, DivergedAtClosing = divergedAtClosing, Progress = new CampaignProgress(2, 1, inDivergence) };
}
