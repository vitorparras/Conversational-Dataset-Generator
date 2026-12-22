using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Campaigning;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The screens of the agreement at addresses of the test, over two measurements made by the piece of production: a table of the diagnosis holds a result shown, one hidden for being small and one
/// hidden along with it, and a result of a small base stands beside a reliable one.
/// </summary>
internal static class MeasurementPieceCase
{
    /// <summary>Each screen at the address of its slug.</summary>
    internal static readonly IReadOnlyDictionary<string, Type> Screens = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["resumo"] = typeof(MeasurementScreen),
        ["onde"] = typeof(MeasurementWhereScreen),
        ["pessoas"] = typeof(MeasurementReadersScreen),
        ["anteriores"] = typeof(MeasurementSeriesScreen),
    };

    internal static ScreenParts Parts() => new() { Screens = Map };

    internal static string AddressOf(string slug) => $"/zqx-concordancia-6240/{slug}";

    private static void Map(IEndpointRouteBuilder routes)
    {
        var readings = MeasurementCase.Items(1, 60, MeasurementCase.A, MeasurementCase.A)
            .Concat(MeasurementCase.Items(61, 12, MeasurementCase.A, MeasurementCase.B)).Concat(MeasurementCase.Items(73, 2, MeasurementCase.C, MeasurementCase.C)).ToList();
        var again = Enumerable.Range(1, 12).Select(item => MeasurementCase.Read(item, MeasurementCase.One, item > 9 ? MeasurementCase.B : MeasurementCase.A) with { SecondPass = true });
        var view = MeasurementCase.View(readings.Take(80), [.. readings, .. again]) with
        {
            Before = MeasurementCase.Campaign with { Id = 11, Number = 1, TaxonomyVersion = "zqx-1" },
        };
        foreach (var (slug, screen) in Screens)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => ScreenResult.Of(context, screen, MeasurementScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal) { ["View"] = view }))
                .WithMetadata(ScreenAccess.Everyone);
        }
    }
}

/// <summary>The host of the screens of the agreement, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class MeasurementHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the agreement was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(MeasurementPieceCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
