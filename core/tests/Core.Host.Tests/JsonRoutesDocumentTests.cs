using System.Reflection;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Platform.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Core.Host.Tests;

/// <summary>
/// The description in OpenAPI of the JSON routes (escopo na issue #1116), made in the process from the composition of the host as it maps them and compared with the file kept in the
/// documentation. The host serves no description: only this test makes it, with the package of OpenAPI that only this project carries.
/// </summary>
public sealed class JsonRoutesDocumentTests
{
    private const string DocumentName = "v1";

    private const string Kept = "docs/arquitetura/rotas-json.openapi.json";

    private static readonly HashSet<string> Documented =
    [
        "GET status",
        "POST analysis",
        "GET audit/server",
        "POST people/{id}/deactivate",
        "POST session",
        "DELETE session",
        "GET session",
        "GET custody/verification",
        "POST custody/verification",
        "GET taxonomy",
        "POST annotations",
        "GET annotations/form/{item}",
        "GET annotations/form/conversation/{conversation}",
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheDescriptionOfTheJsonRoutesIsTheOneKeptInTheDocumentation()
    {
        var made = await DescribedAsync();
        var written = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(Kept));
        await File.WriteAllTextAsync(written, made, Token);

        var kept = (await File.ReadAllTextAsync(KeptPath(), Token)).ReplaceLineEndings("\n");

        if (!string.Equals(kept, made, StringComparison.Ordinal))
        {
            Assert.Fail($"A descrição das rotas JSON mudou e {Kept} não a acompanha ({FirstDifference(kept, made)}). Se a mudança é a pretendida, copie {written} para {Kept}.");
        }
    }

    /// <summary>Not only the schemas: a route whose description breaks its lines as Windows does reaches the document with the line feed alone, as every other description.</summary>
    [Fact]
    public async Task EveryDescriptionOfTheDocumentBreaksItsLinesWithTheLineFeedAlone()
    {
        var made = await DescribedAsync(options => options.AddOperationTransformer((operation, _, _) =>
        {
            operation.Description = "zqx-first\r\nzqx-second";
            return Task.CompletedTask;
        }));

        using var document = JsonDocument.Parse(made);
        var descriptions = Descriptions(document.RootElement).ToList();

        Assert.Contains("zqx-first\nzqx-second", descriptions);
        Assert.DoesNotContain(descriptions, description => description.Contains('\r', StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnlyTheJsonRoutesDeclareAProblemSoNoScreenIsGivenOne()
    {
        await using var app = await StartedAsync(_ => { });

        var declaring = RoutesOf(app)
            .Where(route => route.Endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().Any(produced => produced.Type == typeof(ProblemDetails)))
            .Select(route => route.Name);

        Assert.Equal(Documented.Where(route => route != "GET status").Order(StringComparer.Ordinal), declaring.Order(StringComparer.Ordinal));
    }

    /// <summary>A route the host maps that is no screen nor asset of the screens is a JSON route, which the description must carry: none is left out of it.</summary>
    [Fact]
    public async Task EveryRouteThatIsNoScreenNorAssetIsInTheDescription()
    {
        await using var app = await StartedAsync(_ => { });
        var screens = typeof(ScreenPaths).GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!)
            .Append(ScreenAssets.ScriptRoute).Append(ScreenAssets.StyleRoute).Select(FirstSegment).ToHashSet(StringComparer.Ordinal);

        var others = RoutesOf(app).Where(route => !screens.Contains(FirstSegment(route.Endpoint.RoutePattern.RawText!))).Select(route => route.Name);

        Assert.Equal(Documented.Order(StringComparer.Ordinal), others.Order(StringComparer.Ordinal));
    }

    /// <summary>Each route the host maps, named by its method and its path, as <see cref="Documented"/> names them.</summary>
    private static IEnumerable<(string Name, RouteEndpoint Endpoint)> RoutesOf(IEndpointRouteBuilder app) =>
        app.DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods.Select(method => ($"{method} {endpoint.RoutePattern.RawText!.TrimStart('/')}", endpoint)));

    /// <summary>The first segment of a path, which tells a screen from a JSON route: the screens speak Portuguese, the JSON routes English.</summary>
    private static string FirstSegment(string path) => path.TrimStart('/').Split('/')[0];

    /// <summary>The description of the routes in <see cref="Documented"/>, from the real composition of the host, with no address of a server, which changes from one run to the next.</summary>
    private static async Task<string> DescribedAsync(Action<OpenApiOptions>? more = null)
    {
        await using var app = await StartedAsync(services => _ = services.AddOpenApi(DocumentName, options =>
        {
            options.ShouldInclude = description => Documented.Contains($"{description.HttpMethod} {description.RelativePath}");
            _ = options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo { Title = "Rotas JSON do host", Version = DocumentName };
                document.Servers = [];
                return Task.CompletedTask;
            });

            // The host refuses an unknown member of what it reads, which the schemas follow; a problem still carries the members of its extensions.
            _ = options.AddSchemaTransformer((schema, context, _) =>
            {
                schema.AdditionalPropertiesAllowed |= context.JsonTypeInfo.Type == typeof(ProblemDetails);
                return Task.CompletedTask;
            });
            more?.Invoke(options);
        }));

        var document = await app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(DocumentName).GetOpenApiDocumentAsync(Token);

        // The compiler writes the XML documentation every description comes from, of a schema or of a route, with the line break of the system that builds it, escaped in the text.
        // shortcut: a text with a backslash before "r" and a line break would lose the "r"; walk the descriptions of the document if one ever holds that.
        var text = (await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, Token)).Replace("\\r\\n", "\\n", StringComparison.Ordinal);
        return text.ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>Every text under a <c>description</c> member of the document, at any depth.</summary>
    private static IEnumerable<string> Descriptions(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var description in element.EnumerateArray().SelectMany(Descriptions))
            {
                yield return description;
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name == "description" && property.Value.ValueKind == JsonValueKind.String)
                {
                    yield return property.Value.GetString()!;
                    continue;
                }

                foreach (var description in Descriptions(property.Value))
                {
                    yield return description;
                }
            }
        }
    }

    /// <summary>The real composition of the host with every route it maps, started: its routes reach the description only when the pipeline is built.</summary>
    private static async Task<WebApplication> StartedAsync(Action<IServiceCollection> services)
    {
        var builder = CompositionRoot.ClosedBuilder(HostProcess.FreePlainAddress().GetLeftPart(UriPartial.Authority));
        CompositionRoot.Compose(builder, ClosedConfiguration.Load(new ConfigurationSchema([HostConfiguration.Section])).View, fileLog: null);
        services(builder.Services);
        var app = builder.Build();
        HostRoutes.Map(app, RecognizerKind.Fake);
        await app.StartAsync(Token);
        return app;
    }

    /// <summary>The first line where the two texts part, with what each holds there, so that a run whose files are not kept still shows the difference.</summary>
    private static string FirstDifference(string kept, string made)
    {
        var keptLines = kept.Split('\n');
        var madeLines = made.Split('\n');
        var line = Enumerable.Range(0, Math.Max(keptLines.Length, madeLines.Length))
            .First(index => !string.Equals(keptLines.ElementAtOrDefault(index), madeLines.ElementAtOrDefault(index), StringComparison.Ordinal));
        return $"linha {line + 1}: esperada «{keptLines.ElementAtOrDefault(line) ?? "fim do arquivo"}», gerada «{madeLines.ElementAtOrDefault(line) ?? "fim do arquivo"}»";
    }

    private static string KeptPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, Kept)))
        {
            directory = directory.Parent;
        }

        return Path.Combine((directory ?? throw new InvalidOperationException($"{Kept} was not found above the test binaries.")).FullName, Kept);
    }
}
