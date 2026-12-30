using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The span a person reports is stretched over the whole address it touches, counted in code points.</summary>
public sealed class AddressStretchesTests
{
    [Fact]
    public void SpanInAnAddressIsStretchedOverTheWholeOfIt() =>
        Assert.Equal(2..14, AddressStretches.Whole(Boundaries.CodePoints("\U0001F600 zqx@casa.zqx fim"), 2..5));
}
