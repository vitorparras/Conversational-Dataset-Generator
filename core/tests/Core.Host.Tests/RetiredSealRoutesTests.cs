namespace Core.Host.Tests;

/// <summary>
/// The routes of JSON of the seal of the manual situation are retired (#1116): the screen of the seal issues and confirms it, so the composition of the host maps neither. The 404 that a
/// session of the technical administration receives for them is in ManualSealHostTests, which has the database such a session needs.
/// </summary>
public sealed class RetiredSealRoutesTests
{
    public static TheoryData<string, string> Retired => new() { { "GET", "/custody/seal" }, { "POST", "/custody/seal/confirmation" } };

    [Theory]
    [MemberData(nameof(Retired))]
    public void ARetiredRouteOfTheSealIsNotMappedByTheComposition(string method, string route) =>
        Assert.DoesNotContain(MappedRoutes.Read(), mapped => mapped.Method == method && mapped.Pattern == route);
}
