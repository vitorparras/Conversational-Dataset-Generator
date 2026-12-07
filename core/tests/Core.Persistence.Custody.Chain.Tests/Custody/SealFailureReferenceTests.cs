using Core.Persistence.Custody.Verification;

namespace Core.Persistence.Tests.Custody;

/// <summary>The reference that says the seal did not hold, written and read back without a database: the words of each motive, after who asked when someone did.</summary>
public sealed class SealFailureReferenceTests
{
    [Theory]
    [InlineData(null, SealOutcome.CountBelowSealed, "seal/count-below")]
    [InlineData(null, SealOutcome.DigestDiffers, "seal/digest-differs")]
    [InlineData("requested-by/41", SealOutcome.CountBelowSealed, "requested-by/41/seal/count-below")]
    [InlineData("requested-by/41", SealOutcome.DigestDiffers, "requested-by/41/seal/digest-differs")]
    public void ReferenceNamesTheMotiveAndIsReadBack(string? requester, SealOutcome motive, string reference)
    {
        Assert.Equal(reference, SealFailureReference.Of(requester, motive));
        Assert.Equal(motive, SealFailureReference.From(reference));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("requested-by/41")]
    [InlineData("seal/")]
    public void ReferenceWithoutAMotiveNamesNone(string? reference) => Assert.Null(SealFailureReference.From(reference));
}
