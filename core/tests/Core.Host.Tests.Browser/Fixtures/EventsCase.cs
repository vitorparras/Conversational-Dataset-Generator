using Core.Host.Endpoints;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screen of the events of access with the real route and a real chain: one domain granted to the curation, written as the chain writes it, a reading of the
/// curation under that grant, and a route refused to the annotation.
/// </summary>
internal static class EventsCase
{
    public const string Domain = "zqx-dominio-a";

    public static ScreenParts Parts { get; } = new()
    {
        Services = static (services, setup) => _ = services
            .AddSingleton(provider => new AccessSeries(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>())),
        Screens = EventsScreensEndpoint.Map,
        // The reading names the item 1, which the database finds in the domain of the grant (#115); the item is the one of an accepted batch, written as the owner.
        Prepare = static database => database.RunAsOwnerAsync(
            [
                $"INSERT INTO public.domain (name) VALUES ('{Domain}')",
                .. SeededBatches.Statements(1),
                "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)",
                ItemTexts.VersionRow(1),
                "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
                + $"sanitization_counts) VALUES (1, 1, '\x01', '\x02', '\x05', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}')",
                "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text",
            ]),
        Finish = static started => started.Database.RunAsOwnerAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + $"SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', p.function_name FROM public.person p, public.domain d WHERE p.name = '{started.Curator}'",
            "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT true, 'domain_grant', id, 'domain_granted', 'administrative_act', term_reference FROM public.domain_grant",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT person_id, false, 'item_text', 1, 'pseudonymized_text_read', 'content_read', 'concessao/' || id FROM public.domain_grant",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + $"SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', 'custodia' FROM public.person WHERE name = '{started.Annotator}'"),
    };
}
