using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The page of the audit over a chain of three accesses, oldest first: a grant of the second domain by the system, a reading by the person under that grant of an item of that
/// domain, and a route refused to the same person (#1308). Each line carries who acted, the domain of its item, the route only of a refusal, the term only of a reading under a grant
/// and the grantee only of a grant; the filter keeps the refusals, the person or the domain asked, and the page skips and takes what it is told, up to its bounds.
/// </summary>
[Trait("Category", "Database")]
public sealed class AccessSeriesTests
{
    private const string Person = "zqx-annotator";
    private const string Domain = "zqx-domain-b";
    private const string Route = "zqx-rota-recusada";
    private const string Term = "zqx-termo/1";

    private static readonly AccessFilter Day = new(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachLineCarriesItsPersonDomainRouteTermAndGrantee()
    {
        await using var database = await WorldAsync();
        var (person, grant) = await IdentifiersAsync(database);

        var page = await PageAsync(database, Day);

        Assert.Equal(
            [
                (Person, null, CustodyStep.AccessRefused, CustodyReason.RouteNotReached, new CustodyItem(CustodyItemKind.Person, person), Route, null, null),
                (Person, Domain, CustodyStep.PseudonymizedTextRead, CustodyReason.ContentRead, new CustodyItem(CustodyItemKind.ItemText, 1), null, Term, null),
                (null, Domain, CustodyStep.DomainGranted, CustodyReason.AdministrativeAct, new CustodyItem(CustodyItemKind.DomainGrant, grant), null, null, Person),
            ],
            page.Select(line => (line.Person, line.Domain, line.Step, line.Reason, line.Item, line.Route, line.Term, line.Grantee)));
    }

    [DatabaseFact]
    public async Task CodeLookedUpSaysWhoAskedAndNotWhoseItIs()
    {
        await using var database = await WorldAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + $"SELECT id, false, 'campaign', 7, 'campaign_label_read', 'administrative_act', 'pessoa/' || id FROM public.person WHERE name = '{Person}'");

        var line = (await PageAsync(database, Day))[0];

        Assert.Equal(
            (Person, CustodyStep.CampaignLabelRead, new CustodyItem(CustodyItemKind.Campaign, 7), null, null, null),
            (line.Person, line.Step, line.Item, line.Route, line.Term, line.Grantee));
    }

    [DatabaseFact]
    public async Task RequestToExportOpenedSaysWhoReadAndWhichRequest()
    {
        await using var database = await WorldAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + $"SELECT id, false, 'export_request', 7, 'export_request_read', 'administrative_act' FROM public.person WHERE name = '{Person}'");

        var line = (await PageAsync(database, Day))[0];

        Assert.Equal((Person, CustodyStep.ExportRequestRead, new CustodyItem(CustodyItemKind.ExportRequest, 7)), (line.Person, line.Step, line.Item));
    }

    [DatabaseFact]
    public async Task EveryActOnARequestToExportIsAnAccessOfTheSeries()
    {
        const string Set = "campanha=1;itens=3;fora=0;conjunto=' || repeat('a', 64) || '";
        const string Versions = ";nucleo=1.0;sanitizacao=' || repeat('b', 64)";
        await using var database = await WorldAsync();
        await database.RunAsOwnerAsync(
            [
                Act("export_requested", $"'{Set}'"),
                Act("export_approved", $"'{Set};pediu=1;ate=20261231T000000Z'"),
                Act("export_refused", $"'{Set};pediu=1;motivo=wrong_set'"),
                Act("export_produced", $"'producao=1;conteudo=' || repeat('c', 64) || ';selo=1{Versions}", byTheSystem: true),
                Act("export_blocked", $"'producao=1;conferencia=2{Versions}", byTheSystem: true),
                Act("export_released", "'achado=1;motivo=amount'"),
                Act("export_delivered", "'entrega=1;producao=1;marca=BCDFGHJKLMNP;conteudo=' || repeat('c', 64) || ';arquivo=' || repeat('d', 64) || ';condicao=zqx_aberta'"),
            ]);

        var page = await PageAsync(database, Day with { Take = 7 });

        Assert.Equal(
            [
                (CustodyStep.ExportDelivered, Person), (CustodyStep.ExportReleased, Person), (CustodyStep.ExportBlocked, null), (CustodyStep.ExportProduced, null),
                (CustodyStep.ExportRefused, Person), (CustodyStep.ExportApproved, Person), (CustodyStep.ExportRequested, Person),
            ],
            page.Select(line => (line.Step, line.Person)));
        Assert.All(page, line => Assert.Equal((new CustodyItem(CustodyItemKind.ExportRequest, 7), null, null), (line.Item, line.Route, line.Term)));
    }

    [DatabaseFact]
    public async Task RefusalsAloneKeepOnlyTheRouteRefused()
    {
        await using var database = await WorldAsync();

        var page = await PageAsync(database, Day with { RefusalsOnly = true });

        Assert.Equal([CustodyStep.AccessRefused], page.Select(line => line.Step));
    }

    [DatabaseFact]
    public async Task PersonAskedKeepsOnlyWhatTheyDid()
    {
        await using var database = await WorldAsync();

        var page = await PageAsync(database, Day with { Person = Person });

        Assert.Equal([CustodyStep.AccessRefused, CustodyStep.PseudonymizedTextRead], page.Select(line => line.Step));
    }

    [DatabaseFact]
    public async Task DomainAskedKeepsOnlyTheLinesOfItsItems()
    {
        await using var database = await WorldAsync();

        var page = await PageAsync(database, Day with { Domain = Domain });

        Assert.Equal([CustodyStep.PseudonymizedTextRead, CustodyStep.DomainGranted], page.Select(line => line.Step));
    }

    [DatabaseFact]
    public async Task PageSkipsAndTakesWhatItIsTold()
    {
        await using var database = await WorldAsync();

        var page = await PageAsync(database, Day with { Skip = 1, Take = 2 });

        Assert.Equal([CustodyStep.PseudonymizedTextRead, CustodyStep.DomainGranted], page.Select(line => line.Step));
    }

    [DatabaseFact]
    public async Task PageAtTheBoundsOfSkipAndTakeIsRead()
    {
        await using var database = await WorldAsync();

        var page = await PageAsync(database, Day with { Skip = 1_000_000, Take = 101 });

        Assert.Empty(page);
    }

    private static async Task<IReadOnlyList<AccessEvent>> PageAsync(ScratchDatabase database, AccessFilter filter)
    {
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        return await new AccessSeries(source).PageAsync(filter, Token);
    }

    private static string Act(string step, string reference, bool byTheSystem = false) =>
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + $"SELECT {(byTheSystem ? "NULL, true" : "id, false")}, 'export_request', 7, '{step}', 'administrative_act', {reference} FROM public.person WHERE name = '{Person}'";

    private static async Task<(long Person, long Grant)> IdentifiersAsync(ScratchDatabase database)
    {
        var person = Assert.Single(await database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.person WHERE name = '{Person}'"));
        var grant = Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.domain_grant"));
        return (long.Parse(person, CultureInfo.InvariantCulture), long.Parse(grant, CultureInfo.InvariantCulture));
    }

    private static async Task<ScratchDatabase> WorldAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Person}', 'Anotação')",
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + $"SELECT id, 2, now() + interval '30 days', 'zqx-finalidade', '{Term}', 'Anotação' FROM public.person WHERE name = '{Person}'");
        await database.RunAsOwnerAsync([.. SeededBatches.Statements(1, 2), "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '2', true)",
            ItemTexts.VersionRow(2), EventDomainTests.Item, EventDomainTests.MapOfTheItem]);
        await database.RunAsOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT NULL, true, 'domain_grant', g.id, 'domain_granted', 'administrative_act', g.term_reference FROM public.domain_grant g",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT g.person_id, false, 'item_text', 1, 'pseudonymized_text_read', 'content_read', 'concessao/' || g.id FROM public.domain_grant g",
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + $"SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', '{Route}' FROM public.person WHERE name = '{Person}'");
        return database;
    }
}
