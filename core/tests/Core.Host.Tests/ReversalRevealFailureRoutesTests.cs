using System.Net;
using Core.Host.Endpoints;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ReversalRevealRoutesTests;
using static Core.Host.Tests.ReversalScreensWorld;

namespace Core.Host.Tests;

/// <summary>
/// The revelation of a marker that meets a failure, behind the real gates: refused by the chain, it shows nothing and writes nothing; recorded with the identity not read, the page says so and
/// offers a new request; in conflict with another writer, it runs again by itself.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalRevealFailureRoutesTests
{
    private const string NotRead = "Não revelado:</span> a revelação foi registrada, mas a identidade não pôde ser lida.";

    [DatabaseFact]
    public async Task RevelationTheChainRefusesShowsAndWritesNothing()
    {
        await using var world = await StartAsync();
        var (request, _) = await AuthorizedAsync(world);
        await world.RefuseInTheChainAsync("reversal_revealed");

        var refused = await world.PostAsync(ScreenPaths.ReversalRevealOf(request), Nothing);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("Não revelado:</span> a cadeia de custódia não aceitou o registro, e a identidade não foi mostrada.", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotMatch(AskAgain, refused.Page);
        Assert.DoesNotContain(Original, refused.Page, StringComparison.Ordinal);
        Assert.Equal(("0", ""), (await world.ScalarAsync(CountRevelations), await world.ScalarAsync(Steps)));
    }

    [DatabaseFact]
    public async Task RevelationRecordedWithTheMapNotReadSaysSoAndOffersANewRequest()
    {
        await using var world = await StartAsync();
        var (request, _) = await AuthorizedAsync(world);
        await world.RefuseInTheChainAsync("reversal_entries_read");

        var unread = await world.PostAsync(ScreenPaths.ReversalRevealOf(request), Nothing);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, unread.Status);
        Assert.Contains(NotRead, unread.Page, StringComparison.Ordinal);
        Assert.Matches(AskAgain, unread.Page);
        Assert.DoesNotContain(Original, unread.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "reversal_revealed"), (await world.ScalarAsync(CountRevelations), await world.ScalarAsync(Steps)));
    }

    [DatabaseFact]
    public async Task RevelationRecordedOfAMarkerTheMapDoesNotHoldSaysSoAndOffersANewRequest()
    {
        await using var world = await StartAsync();
        var (request, _) = await AuthorizedAsync(world);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.reversal_request DISABLE TRIGGER reversal_request_change_is_bounded; "
            + $"UPDATE content.reversal_request SET marker = 'PESSOA_00000001' WHERE id = {request}; "
            + "ALTER TABLE content.reversal_request ENABLE ALWAYS TRIGGER reversal_request_change_is_bounded");

        var unread = await world.PostAsync(ScreenPaths.ReversalRevealOf(request), Nothing);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, unread.Status);
        Assert.Contains(NotRead, unread.Page, StringComparison.Ordinal);
        Assert.Matches(AskAgain, unread.Page);
        Assert.DoesNotContain(Original, unread.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "reversal_revealed,reversal_entries_read"), (await world.ScalarAsync(CountRevelations), await world.ScalarAsync(Steps)));
    }

    [DatabaseTheory]
    [InlineData("reversal_revealed")]
    [InlineData("reversal_entries_read")]
    public async Task ConflictOfTheRevelationOrOfTheReadingOfTheMapRunsAgainByItself(string step)
    {
        await using var world = await StartAsync();
        var (request, _) = await AuthorizedAsync(world);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE SEQUENCE public.zqx_tries; CREATE FUNCTION public.zqx_conflicts_once() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN IF nextval('public.zqx_tries') = 1 THEN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END IF; RETURN NEW; END $f$; "
            + $"CREATE TRIGGER zqx_conflicts_once BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = '{step}') EXECUTE FUNCTION public.zqx_conflicts_once()");

        var revealed = await world.PostAsync(ScreenPaths.ReversalRevealOf(request), Nothing).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.OK, "2"), (revealed.Status, await world.ScalarAsync("SELECT last_value::text FROM public.zqx_tries")));
        Assert.Contains(Original, revealed.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "reversal_revealed,reversal_entries_read"), (await world.ScalarAsync(CountRevelations), await world.ScalarAsync(Steps)));
    }
}
