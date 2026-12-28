using Core.Boundary.Http;
using Core.Host.Screens;
using Core.Host.Supervision;
using Core.Persistence.People;
using Core.Platform.Configuration;
using Core.Platform.Versions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screens of the administration of the system, which read and change nothing: the configuration in force (#603) and the state of the system (#604).
/// Each one is reached by the technical administration and the audit, with an entry in the menu.
/// </summary>
internal static class SystemScreensEndpoint
{
    private const int StatePlace = 90;
    private const int ConfigurationPlace = 91;

    /// <summary>The functions that read the state and the configuration of the system (policy 006).</summary>
    internal static string[] Readers { get; } = [PersonFunctions.Administration, PersonFunctions.Audit];

    internal static void Map(IEndpointRouteBuilder endpoints, RecognizerKind recognizer)
    {
        _ = endpoints.MapGet(
                ScreenPaths.State,
                (HttpContext context, [AsParameters] StatusSources sources, [FromServices] VersionReport versions, [FromServices] IServiceVersionReader service) =>
                    StateAsync(context, (SystemState.Status(sources, recognizer), sources.Watch.LastRestart), versions, service))
            .WithMetadata(ScreenAccess.Of(SystemStateScreen.Title, StatePlace, Readers));
        _ = endpoints.MapGet(ScreenPaths.Configuration, InForce)
            .WithMetadata(ScreenAccess.Of(ConfigurationScreen.Title, ConfigurationPlace, Readers));
    }

    private static async Task<RazorComponentResult<ScreenFrame>> StateAsync(
        HttpContext context, (StatusResponse Status, LastRestart? LastRestart) now, VersionReport versions, IServiceVersionReader service)
    {
        var status = now.Status;
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(SystemStateScreen.State)] = status,
            [nameof(SystemStateScreen.LastRestart)] = now.LastRestart,
            [nameof(SystemStateScreen.SealLink)] = status.SealWarning is not null && context.Features.Get<ScreenReach>() is { } reach && reach.Reaches(SealScreensEndpoint.Access),
            [nameof(SystemStateScreen.Versions)] = await SystemState.VersionsAsync(versions, service, context.RequestAborted),
        };
        return ScreenResult.Of(context, typeof(SystemStateScreen), SystemStateScreen.Title, screen);
    }

    private static RazorComponentResult<ScreenFrame> InForce(HttpContext context, [FromServices] EffectiveConfiguration configuration) =>
        ScreenResult.Of(
            context, typeof(ConfigurationScreen), ConfigurationScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(ConfigurationScreen.Entries)] = configuration.Entries });
}
