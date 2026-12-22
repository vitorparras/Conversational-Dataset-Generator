using System.Diagnostics.CodeAnalysis;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Campaigning;
using Core.Persistence.Content.Opinions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>The screen of the opinion at addresses of the test, one for each of its states, over opinions given by the rule of production.</summary>
internal static class OpinionPieceCase
{
    /// <summary>What each address draws: not ready with a count hidden, to each of the two functions; ready; and outdated.</summary>
    internal static readonly IReadOnlyDictionary<string, OpinionView> Views = new Dictionary<string, OpinionView>(StringComparer.Ordinal)
    {
        ["avaliacao"] = OpinionCase.View(byTheEvaluation: true, Unfinished),
        ["curadoria"] = OpinionCase.View(byTheEvaluation: false, Unfinished),
        ["pronto"] = OpinionCase.View(byTheEvaluation: true, OpinionCase.Settled(1, 40)),
        ["desatualizado"] = OpinionCase.View(byTheEvaluation: true, OpinionCase.Settled(1, 40), current: false),
    };

    private static IEnumerable<StandingItem> Unfinished =>
        [.. OpinionCase.Settled(1, 40), .. OpinionCase.Open(41, 6), .. OpinionCase.Unread(47, 7), .. OpinionCase.Undecided(54, 3), .. OpinionCase.Emptied(57, 6)];

    internal static ScreenParts Parts() => new() { Screens = Map };

    internal static string AddressOf(string slug) => $"/zqx-parecer-6250/{slug}";

    private static void Map(IEndpointRouteBuilder routes)
    {
        foreach (var (slug, view) in Views)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => ScreenResult.Of(
                    context, typeof(OpinionScreen), OpinionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(OpinionScreen.View)] = view }))
                .WithMetadata(ScreenAccess.Everyone);
        }
    }
}

/// <summary>The host of the screen of the opinion, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class OpinionHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the opinion was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(OpinionPieceCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
