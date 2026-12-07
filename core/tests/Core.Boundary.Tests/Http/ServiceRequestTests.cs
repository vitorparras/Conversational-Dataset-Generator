using Core.Boundary.Http;

namespace Core.Boundary.Tests.Http;

/// <summary>The secret travels in the options of the request under a name of its own, where the connection finds it.</summary>
public sealed class ServiceRequestTests
{
    [Fact]
    public void SecretIsKeptUnderItsOwnNameAndNotUnderANamelessOption()
    {
        using var request = new HttpRequestMessage();

        request.AddSecret("zqx-secret");

        Assert.True(request.Options.TryGetValue(ServiceRequest.SecretOption, out var kept));
        Assert.Equal("zqx-secret", kept);
        Assert.False(request.Options.TryGetValue(new HttpRequestOptionsKey<string>(string.Empty), out _));
    }
}
