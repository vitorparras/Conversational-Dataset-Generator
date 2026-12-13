using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Trial;
using Core.Persistence.People;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the domain of work behind the real gates and the source of grants of production: the curation holds one domain, with the curation; the annotation holds two, annotating in
/// <see cref="Annotated"/> and curating in <see cref="Curated"/>. Each function reaches a screen of its own, <see cref="OfCuration"/> and <see cref="OfAnnotation"/>, so the menu says
/// which function the domain of work gives.
/// </summary>
internal static class DomainWorkCase
{
    public const string Annotated = "zqx-dominio-a";
    public const string Curated = "zqx-dominio-b";
    public const string OfCuration = "/zqx-curadoria-1120";
    public const string OfAnnotation = "/zqx-anotacao-1120";
    public const string CurationCaption = "Curadoria";
    public const string AnnotationCaption = "Anotação";

    public static ScreenParts Parts { get; } = new()
    {
        Services = static (services, setup) => _ = services.AddSingleton<DomainGrants>(provider => new RegisteredDomainGrants(provider.GetRequiredService<NpgsqlDataSource>())),
        Screens = MapScreens,
        Prepare = static database => database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Annotated}'), ('{Curated}')"),
        Finish = static started => started.Database.RunAsOwnerAsync(
            Grant(started.Curator, Curated, PersonFunctions.Curation), Grant(started.Annotator, Annotated, AnnotationCaption), Grant(started.Annotator, Curated, PersonFunctions.Curation)),
    };

    private static string Grant(string person, string domain, string function) =>
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + $"SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', '{function}' "
        + $"FROM public.person p, public.domain d WHERE p.name = '{person}' AND d.name = '{domain}'";

    private static void MapScreens(IEndpointRouteBuilder routes)
    {
        _ = routes.MapGet(OfCuration, Show).WithMetadata(ScreenAccess.Of(CurationCaption, 10, PersonFunctions.Curation));
        _ = routes.MapGet(OfAnnotation, Show).WithMetadata(ScreenAccess.Of(AnnotationCaption, 20, AnnotationCaption));
    }

    private static RazorComponentResult<ScreenFrame> Show(HttpContext context) => ScreenResult.Of(context, typeof(BareScreen), "Tela de ensaio");
}
