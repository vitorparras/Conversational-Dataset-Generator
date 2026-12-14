using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reversal.ReversalReveals;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The kinds of item of an event the filter of the audit by domain lists beyond the batch, the item and the grant: a rerun of the sanitization, and a request, its authorization and
/// its revelation, all in the first domain. Each is listed among the items of its domain and of no other, and its domain is answered by the function that finds the domain of an event.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainEventItemsOfContentTests
{
    private const string Rerun = "INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by) VALUES (1, @version, @person) RETURNING id";

    private const string ListedOf = """
        SELECT coalesce(string_agg(i.item_kind || ':' || i.item_id, ',' ORDER BY i.item_kind), '') FROM public.domain_event_items(@domain) i
        WHERE i.item_kind IN ('sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation')
        """;

    private const string DomainsOf = """
        SELECT concat_ws(',', public.event_domain('sanitization_rerun', @rerun), public.event_domain('reversal_request', @request),
                         public.event_domain('reversal_authorization', @authorization), public.event_domain('reversal_revelation', @revelation))
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RerunAndReversalAreListedInTheirDomainOnlyAndAnswerIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);
        var rerun = (long)(await world.InDomainAsync(1, Rerun, ("version", ItemTexts.Version), ("person", await world.PersonAsync("zqx-curator"))))!;
        var revelation = (long)(await world.InDomainAsync(1, "SELECT max(id) FROM content.reversal_revelation"))!;

        var listed = (string)(await world.InDomainAsync(1, ListedOf, ("domain", 1)))!;
        var listedElsewhere = (string)(await world.InDomainAsync(2, ListedOf, ("domain", 2)))!;
        var domains = (string)(await world.InDomainAsync(
            2, DomainsOf, ("rerun", rerun), ("request", authorized.Request), ("authorization", authorized.Authorization), ("revelation", revelation)))!;

        Assert.Equal(ReversalOutcome.Recorded, revealed.Outcome);
        Assert.Equal(
            ($"reversal_authorization:{authorized.Authorization},reversal_request:{authorized.Request},reversal_revelation:{revelation},sanitization_rerun:{rerun}", string.Empty, "1,1,1,1"),
            (listed, listedElsewhere, domains));
    }
}
