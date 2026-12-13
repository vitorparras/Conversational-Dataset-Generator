namespace Core.Host.Endpoints;

/// <summary>The pages of whoever has no session yet, mapped together: the entry and the registration of the first person, whose address exists only while nobody is registered.</summary>
internal static class EntryRoutes
{
    internal static void Use(IApplicationBuilder app) => FirstOperatorEndpoint.Use(app);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        EntryPageEndpoint.Map(endpoints);
        FirstOperatorEndpoint.Map(endpoints);
        PasswordDefineEndpoint.Map(endpoints);
    }
}
