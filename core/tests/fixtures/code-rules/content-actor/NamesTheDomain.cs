namespace Fixture.ContentActor;

internal static class NamesTheDomain
{
    public const string Alone = "SELECT set_config('app.domain', @domain, true)";

    public const string WithTheActor = "SELECT set_config('app.domain', @domain, true), set_config('app.actor', @actor, true)";

    public static string Interpolated(int domain) => $"SELECT set_config('app.domain', '{domain}', true)";

    public const string Raw = """SELECT set_config('app.domain', @domain, true)""";

    public const string RawLines = """
        SELECT set_config('app.domain', @domain, true)
        """;
}
