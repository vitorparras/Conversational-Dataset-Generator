using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Boundary.Text;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The screens of the rerun of the sanitization (issue 97) behind the real gates, over a database of their own: the items by version, the confirmation on a page of its own whose POST only queues
/// and leads to the progress, the progress in each of its phases, the batch after the rerun, and the answer of a route that does not exist to whoever is not of the curation.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunRoutesTests
{
    private const string Missing = "/zqx-nao-existe-9741";
    private const string ConfirmLink = $"href=\"{ScreenPaths.RerunConfirm}\"";

    /// <summary>The advisory lock the last try of a confirmation waits on, while a test holds it.</summary>
    private const string Gate = "9741";

    private static readonly string Before = RerunWorld.Before.Version;
    private static readonly string Current = CompositionRoot.StepsOf().Version;

    [DatabaseFact]
    public async Task RerunScreenShowsItemsByVersion()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.ConcludeOneAsync();
        await world.RefuseTheRestAsync();

        var page = await world.GetAsync(ScreenPaths.Rerun);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Matches(Fact("Versão em uso", $"<code>{Current}</code>"), page.Page);
        Assert.Matches(new Regex($">{Current}, em uso, com a troca feita, não entra</th>\\s*<td data-header=\"Itens\" role=\"cell\">1</td>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
        Assert.DoesNotContain("sem a troca de nomes", page.Page, StringComparison.Ordinal);
        Assert.Matches(new Regex($">{Before}</th>\\s*<td data-header=\"Itens\" role=\"cell\">1</td>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
        Assert.Matches(new Regex($"{ConfirmLink}[^>]*>Reexecutar 1 item</a>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
    }

    [DatabaseFact]
    public async Task NothingToRerunSaysSoAndOffersNoButton()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.ConcludeOneAsync();
        await world.ConcludeOneAsync();

        var page = await world.GetAsync(ScreenPaths.Rerun);
        var confirm = await world.GetAsync(ScreenPaths.RerunConfirm);

        Assert.Contains("Nada a reexecutar.", page.Page, StringComparison.Ordinal);
        Assert.Matches(Fact("Itens nela", "2 de 2"), page.Page);
        Assert.DoesNotContain(ConfirmLink, page.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Rerun), (confirm.Status, confirm.Location));
    }

    // A confirmation posted when no item is behind, from a page left open, queues nothing and leads back to the situation.
    [DatabaseFact]
    public async Task ConfirmationWithNothingToRerunLeadsBackToTheSituationAndQueuesNothing()
    {
        const string requests = "SELECT count(*)::text FROM public.custody_event WHERE step = 'sanitization_rerun'";
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.ConcludeOneAsync();
        await world.ConcludeOneAsync();
        var before = await world.Rerun.Submissions.StoredAsync(requests);

        var confirmed = await world.ConfirmAsync();

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Rerun, null), (confirmed.Status, confirmed.Location, (await world.SituationAsync()).OpenRerunId));
        Assert.Equal(before, await world.Rerun.Submissions.StoredAsync(requests));
    }

    [DatabaseFact]
    public async Task RerunIsConfirmedOnItsOwnPage()
    {
        await using var world = await RerunScreensWorld.StartAsync();

        var page = await world.GetAsync(ScreenPaths.RerunConfirm);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains("<h1>Confirmar a reexecução</h1>", page.Page, StringComparison.Ordinal);
        var asked = $"<p class=\"status\">2 itens de zqx-domain-a entram na fila, pela versão {Current}.</p>";
        Assert.Contains(asked, page.Page, StringComparison.Ordinal);
        Assert.Contains($"method=\"post\" action=\"{ScreenPaths.RerunConfirm}\"", page.Page, StringComparison.Ordinal);
        Assert.Contains(">Pôr 2 itens na fila</button>", page.Page, StringComparison.Ordinal);
        Assert.Null((await world.SituationAsync()).OpenRerunId);
    }

    [DatabaseFact]
    public async Task ConfirmationQueuesWithoutTreatingAnyItem()
    {
        await using var world = await RerunScreensWorld.StartAsync();

        _ = await world.ConfirmAsync();

        var progress = await world.Rerun.ProgressAsync((await world.SituationAsync()).OpenRerunId!.Value);
        Assert.Equal((Current, 2L, 0L, 0L, 0L, 0L), (progress.TargetVersion, progress.Queued, progress.Held, progress.Identical, progress.Replaced, progress.Refused));
        Assert.Equal(Before, await world.Rerun.VersionAsync());
    }

    [DatabaseFact]
    public async Task ConfirmedRerunRedirectsToTheProgress()
    {
        await using var world = await RerunScreensWorld.StartAsync();

        var confirmed = await world.ConfirmAsync();

        var open = (await world.SituationAsync()).OpenRerunId!.Value;
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.RerunProgressOf(open)), (confirmed.Status, confirmed.Location));
        Assert.Equal("Na fila", await world.PhaseAsync(open));
    }

    [DatabaseFact]
    public async Task SituationWithAnOpenRerunLinksToItAndOffersNoButton()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());

        var page = await world.GetAsync(ScreenPaths.Rerun);

        Assert.Contains($"Reexecução aberta para a versão em uso</span> <a href=\"{ScreenPaths.RerunProgressOf(open)}\">Acompanhar a reexecução</a>", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ConfirmLink, page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task NewItemOutsideTheOpenRerunIsCountedAndOfferedToBeQueued()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.AcceptLaterAsync();

        var page = await world.GetAsync(ScreenPaths.Rerun);
        var confirm = await world.GetAsync(ScreenPaths.RerunConfirm);

        Assert.Matches(Fact("Itens novos, fora da reexecução aberta", "1"), page.Page);
        Assert.Matches(new Regex($"{ConfirmLink}[^>]*>Reexecutar 1 item</a>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
        Assert.Contains("1 item de zqx-domain-a entra na fila, pela versão", confirm.Page, StringComparison.Ordinal);
        Assert.Contains(">Pôr 1 item na fila</button>", confirm.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SituationWithARerunOpenToAnotherVersionSaysSoAndOffersEveryItemBehind()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(new([new IdentifierStep(new TextBoundaries()), new DestinationsStep()]));

        var page = await world.GetAsync(ScreenPaths.Rerun);

        Assert.Contains($"Reexecução aberta para outra versão</span> <a href=\"{ScreenPaths.RerunProgressOf(open)}\">Acompanhar a reexecução</a>", page.Page, StringComparison.Ordinal);
        Assert.Matches(new Regex($"{ConfirmLink}[^>]*>Reexecutar 2 itens</a>", RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
        Assert.DoesNotContain("Itens novos", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task NewItemConfirmedJoinsTheOpenRerunAndTheActionGoesAway()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.AcceptLaterAsync();

        var confirmed = await world.ConfirmAsync();

        var page = await world.GetAsync(ScreenPaths.Rerun);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.RerunProgressOf(open)), (confirmed.Status, confirmed.Location));
        Assert.Equal(3L, (await world.Rerun.ProgressAsync(open)).Queued);
        Assert.DoesNotContain(ConfirmLink, page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Itens novos", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConfirmationPageWithEveryItemInTheOpenRerunLeadsBackToTheSituation()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        _ = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());

        var confirm = await world.GetAsync(ScreenPaths.RerunConfirm);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Rerun), (confirm.Status, confirm.Location));
    }

    [DatabaseFact]
    public async Task SecondConfirmationLeadsToTheOpenRerun()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var first = await world.ConfirmAsync();

        var second = await world.ConfirmAsync();

        var open = (await world.SituationAsync()).OpenRerunId!.Value;
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.RerunProgressOf(open)), (second.Status, second.Location));
        Assert.Equal((first.Location, 2L), (second.Location, (await world.Rerun.ProgressAsync(open)).Queued));
    }

    [DatabaseFact]
    public async Task ConfirmationTheChainDidNotTakeComesBackOnThePageAndQueuesNothing()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        await world.Rerun.Submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_request_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
            + "CREATE TRIGGER zqx_request_conflicts BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'sanitization_rerun') EXECUTE FUNCTION public.zqx_request_conflicts()");

        var refused = await world.ConfirmAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains(RerunConfirmScreen.NotWritten, refused.Page, StringComparison.Ordinal);
        Assert.Null((await world.SituationAsync()).OpenRerunId);
    }

    [DatabaseFact]
    public async Task ConfirmationNotTakenWhileARerunToTheVersionInForceIsOpenLeadsToIt()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.AcceptLaterAsync();
        await world.Rerun.Submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_request_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
            + "CREATE TRIGGER zqx_request_conflicts BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'sanitization_rerun') EXECUTE FUNCTION public.zqx_request_conflicts()");

        var refused = await world.ConfirmAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains($"{RerunConfirmScreen.NotWrittenWithOpen}</p>", refused.Page, StringComparison.Ordinal);
        Assert.Contains($"<a href=\"{ScreenPaths.RerunProgressOf(open)}\">Acompanhar a reexecução aberta</a>", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(RerunConfirmScreen.NotWritten, refused.Page, StringComparison.Ordinal);
        Assert.Equal((open, 2L), ((await world.SituationAsync()).OpenRerunId, (await world.Rerun.ProgressAsync(open)).Queued));
    }

    // The last try of the losing confirmation waits, inside its transaction, while the other one queues the new item, and then conflicts: no item is left for its page to queue.
    [DatabaseFact]
    public async Task ConfirmationNotTakenAfterAnotherQueuedEveryItemLeadsBackToTheSituation()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.AcceptLaterAsync();
        var database = world.Rerun.Submissions.Database;
        await database.ExecuteAsSuperuserAsync(
            "CREATE SEQUENCE public.zqx_tries; "
            + "CREATE FUNCTION public.zqx_last_try_waits() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "DECLARE n bigint := nextval('public.zqx_tries'); BEGIN "
            + "IF n = 10 THEN PERFORM pg_advisory_xact_lock(" + Gate + "); END IF; "
            + "IF n <= 10 THEN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END IF; RETURN NEW; END $f$; "
            + "CREATE TRIGGER zqx_last_try_waits BEFORE INSERT ON content.sanitization_rerun_item FOR EACH ROW EXECUTE FUNCTION public.zqx_last_try_waits()");
        await using var holder = new NpgsqlConnection(database.SuperuserConnectionString);
        await holder.OpenAsync(TestContext.Current.CancellationToken);
        await RunAsync(holder, "SELECT pg_advisory_lock(" + Gate + ")");

        var losing = world.ConfirmAsync();
        await using (var waiting = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'advisory'", holder))
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
            while ((long)(await waiting.ExecuteScalarAsync(TestContext.Current.CancellationToken))! == 0)
            {
                Assert.False(losing.IsCompleted, "The confirmation ended before its last try waited.");
                Assert.True(DateTimeOffset.UtcNow < deadline, "The last try of the confirmation never waited.");
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }

        var winning = await world.ConfirmAsync();
        await RunAsync(holder, "SELECT pg_advisory_unlock(" + Gate + ")");
        var lost = await losing;

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.RerunProgressOf(open)), (winning.Status, winning.Location));
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Rerun), (lost.Status, lost.Location));
        Assert.Equal(3L, (await world.Rerun.ProgressAsync(open)).Queued);
    }

    [DatabaseFact]
    public async Task ProgressShowsQueuedRunningStoppedAndDone()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var rerun = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var queued = await world.PhaseAsync(rerun);
        _ = await world.Rerun.Queue.TakeAsync(SubmissionWorld.Domain, Current, TestContext.Current.CancellationToken);
        var running = await world.PhaseAsync(rerun);
        world.Rerun.Clock.Advance(SanitizationReruns.Hold + TimeSpan.FromSeconds(1));
        var stopped = await world.PhaseAsync(rerun);
        await world.ConcludeOneAsync();
        await world.ConcludeOneAsync();

        var done = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        Assert.Equal(("Na fila", "Em andamento", "Parado"), (queued, running, stopped));
        Assert.Matches(Phase("Concluída"), done.Page);
        Assert.Matches(Fact("Tratados", "2 de 2"), done.Page);
        Assert.Matches(Fact("Idênticos, não regravados", "2"), done.Page);
        Assert.Matches(Fact("Substituídos", "0"), done.Page);
        Assert.Matches(Fact("Recusados", "0"), done.Page);
        Assert.Matches(Fact("Versão alvo", $"<code>{Current}</code>"), done.Page);
        Assert.DoesNotContain(">Atualizar</a>", done.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConcludedRerunToAnOlderVersionStillShowsItsResult()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        SanitizationSteps older = new([new IdentifierStep(new TextBoundaries()), new DestinationsStep()]);
        var rerun = await world.Rerun.RequestAsync(older);
        await world.Rerun.StartAsync(new SanitizationRerun(new Sanitizer(older, new TextBoundaries())));
        await world.Rerun.IdleAsync();

        var progress = await world.Rerun.ProgressAsync(rerun);
        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        Assert.Equal((older.Version, 0L, 0L), (progress.TargetVersion, progress.Queued + progress.Held, progress.Superseded));
        Assert.NotEqual(Current, progress.TargetVersion);
        Assert.Matches(Phase("Concluída"), page.Page);
        Assert.Matches(Fact("Tratados", "2 de 2"), page.Page);
        Assert.Matches(Fact("Idênticos, não regravados", progress.Identical.ToString(CultureInfo.InvariantCulture)), page.Page);
        Assert.Matches(Fact("Substituídos", progress.Replaced.ToString(CultureInfo.InvariantCulture)), page.Page);
        Assert.Equal(2L, progress.Identical + progress.Replaced);
        Assert.DoesNotContain("A versão em uso mudou", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RerunWithNoItemConcludedWithinTheHoldIsShownStopped()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var rerun = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        world.Rerun.Clock.Advance(SanitizationReruns.Hold - TimeSpan.FromSeconds(1));
        var withinTheHoldOfTheRequest = await world.PhaseAsync(rerun);
        world.Rerun.Clock.Advance(TimeSpan.FromSeconds(2));
        var pastTheHoldOfTheRequest = await world.PhaseAsync(rerun);
        await world.ConcludeOneAsync();
        world.Rerun.Clock.Advance(SanitizationReruns.Hold - TimeSpan.FromSeconds(1));
        var withinTheHoldOfTheLast = await world.PhaseAsync(rerun);
        world.Rerun.Clock.Advance(TimeSpan.FromSeconds(2));

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        Assert.Equal(("Na fila", "Parado", "Em andamento"), (withinTheHoldOfTheRequest, pastTheHoldOfTheRequest, withinTheHoldOfTheLast));
        Assert.Matches(Phase("Parado"), page.Page);
        ScreenPattern.IsFolded(page.Page, "Parado: nenhum item foi concluído no prazo de uma posse.");
        Assert.Contains($"href=\"{ScreenPaths.RerunProgressOf(rerun)}\"", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OpenRerunWhoseTargetIsNoLongerCurrentIsShownSupersededAndNotTaken()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var rerun = await world.Rerun.RequestAsync(new([new IdentifierStep(new TextBoundaries()), new DestinationsStep()]));
        await world.Rerun.StartAsync(RerunScreensWorld.InForce);
        await world.Rerun.IdleAsync();

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        Assert.Equal((2L, 0L), ((await world.Rerun.ProgressAsync(rerun)).Queued, (await world.Rerun.ProgressAsync(rerun)).Held));
        Assert.Matches(Phase("Superada"), page.Page);
        Assert.Contains($"Superada</span> <a href=\"{ScreenPaths.Rerun}\">Pedir a reexecução pela versão em uso</a></p>", page.Page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page.Page, "A versão em uso mudou; esta reexecução não anda mais.");
        Assert.DoesNotContain(">Atualizar</a>", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DatabaseLostWhileRerunningKeepsTheItemsAlreadyTreated()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var rerun = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var opened = 0;
        await world.Rerun.StartAsync(RerunScreensWorld.InForce, async token =>
        {
            if (Interlocked.Increment(ref opened) >= 2)
            {
                throw new NpgsqlException("zqx: the database is gone");
            }

            return await world.Rerun.OpenAsync(token);
        });
        await world.Rerun.IdleAsync();

        await world.Rerun.PastTheHoldAsync();

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));
        var progress = await world.Rerun.ProgressAsync(rerun);
        Assert.Equal((1L, 1L), (progress.Identical + progress.Replaced, progress.Queued + progress.Held));
        Assert.Matches(Phase("Parado"), page.Page);
        Assert.Matches(Fact("Tratados", "1 de 2"), page.Page);
    }

    [DatabaseFact]
    public async Task ReviewAfterRerunShowsTheNewVersion()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var batch = ScreenPaths.BatchOf(world.Rerun.Batch);
        var before = await world.GetAsync(batch);
        _ = await world.ConfirmAsync();
        await world.Rerun.StartAsync(RerunScreensWorld.InForce);
        await world.Rerun.IdleAsync();

        var after = await world.GetAsync(batch);

        Assert.Matches(Fact("Versão da lista de passos", Before), before.Page);
        Assert.Matches(Fact("Versão da lista de passos", Current), after.Page);
        Assert.Matches(Fact("Itens sanitizados", "2 de 2"), after.Page);
    }

    [DatabaseFact]
    public async Task RequestWhoseItemsAnotherRequestClosedIsShownSupersededEvenToTheVersionInForce()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var rerun = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        _ = await world.Rerun.RequestAsync(new([new IdentifierStep(new TextBoundaries()), new DestinationsStep()]));

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        var progress = await world.Rerun.ProgressAsync(rerun);
        Assert.Equal((Current, 2L, 0L), (progress.TargetVersion, progress.Superseded, progress.Queued + progress.Held));
        Assert.Matches(Phase("Superada"), page.Page);
        Assert.Matches(Fact("Tratados", "0 de 2"), page.Page);
        Assert.DoesNotContain(">Resultado</h2>", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RequestTreatedInPartAndThenSupersededShowsItsResultAndTheRefusals()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        await world.AcceptLaterAsync();
        var rerun = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        await world.ConcludeOneAsync();
        await world.RefuseOneAsync();
        _ = await world.Rerun.RequestAsync(new([new IdentifierStep(new TextBoundaries()), new DestinationsStep()]));

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(rerun));

        var refused = Assert.Single((await world.Rerun.ProgressAsync(rerun)).Refusals);
        Assert.Matches(Phase("Superada"), page.Page);
        Assert.Matches(Fact("Tratados", "2 de 3"), page.Page);
        Assert.Matches(Fact("Idênticos, não regravados", "1"), page.Page);
        Assert.Matches(Fact("Substituídos", "0"), page.Page);
        Assert.Matches(Fact("Recusados", "1"), page.Page);
        var row = $">{refused.ItemId}</th>\\s*<td data-header=\"Lote\" role=\"cell\">{refused.BatchId}</td>\\s*<td data-header=\"Motivo\" role=\"cell\">Falhou em todas as tentativas.</td>\\s*</tr>";
        Assert.Matches(new Regex(row, RegexOptions.None, TimeSpan.FromSeconds(1)), page.Page);
    }

    [DatabaseFact]
    public async Task ProgressOfARequestTheDomainDoesNotHaveAnswersNotFound()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var absent = await world.GetAsync(Missing);

        var page = await world.GetAsync(ScreenPaths.RerunProgressOf(open + 1));

        Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absent.Page)), (page.Status, WithoutAddress(page.Page)));
    }

    [DatabaseFact]
    public async Task RerunWorksInTheDomainChosenAndNotInTheFirstGranted()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var confirm = await world.GetAsync(ScreenPaths.RerunConfirm);
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var other = SubmissionWorld.NameOf(SubmissionWorld.OtherDomain);

        var first = await world.GetAsync(ScreenPaths.Rerun);
        var chosen = await world.GetAsync($"{ScreenPaths.Rerun}?{DomainPicker.Field}={other}");
        var followed = await world.GetAsync($"{ScreenPaths.RerunProgressOf(open)}?{DomainPicker.Field}={other}");

        Assert.Contains($"id=\"{ActiveDomain.Field}\" name=\"{ActiveDomain.Field}\" value=\"{SubmissionWorld.NameOf(SubmissionWorld.Domain)}\"", confirm.Page, StringComparison.Ordinal);
        Assert.Contains(ScreenPaths.RerunProgressOf(open), first.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (chosen.Status, followed.Status));
        Assert.DoesNotContain(ScreenPaths.RerunProgressOf(open), chosen.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ProgressOfARequestOfAnotherDomainAnswersNotFound()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var absent = await world.GetAsync(Missing, world.OtherCurator);

        var mine = await world.GetAsync(ScreenPaths.RerunProgressOf(open));
        var situation = await world.GetAsync(ScreenPaths.Rerun, world.OtherCurator);
        var theirs = await world.GetAsync(ScreenPaths.RerunProgressOf(open), world.OtherCurator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (mine.Status, situation.Status));
        Assert.Contains(SubmissionWorld.NameOf(SubmissionWorld.OtherDomain), situation.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPaths.RerunProgressOf(open), situation.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absent.Page)), (theirs.Status, WithoutAddress(theirs.Page)));
    }

    [DatabaseFact]
    public async Task RerunWithoutCurationAnswersNotFound()
    {
        await using var world = await RerunScreensWorld.StartAsync();
        var open = await world.Rerun.RequestAsync(CompositionRoot.StepsOf());
        var absent = await world.GetAsync(Missing, RerunScreensWorld.Annotator);

        var answers = new[]
        {
            await world.GetAsync(ScreenPaths.Rerun, RerunScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.RerunConfirm, RerunScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.RerunProgressOf(open), RerunScreensWorld.Annotator),
            await world.ConfirmAsync(RerunScreensWorld.Annotator),
        };

        Assert.Equal(HttpStatusCode.NotFound, absent.Status);
        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absent.Page)), (answer.Status, WithoutAddress(answer.Page))));
        Assert.Equal(open, (await world.SituationAsync()).OpenRerunId);
        Assert.Equal(2L, (await world.Rerun.ProgressAsync(open)).Queued);
    }

    private static Regex Phase(string shown) =>
        new($"<p class=\"status\"><span class=\"mark[^\"]*\"><span class=\"mark__shape\" aria-hidden=\"true\">[^<]*</span>{Regex.Escape(shown)}</span>", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Regex Fact(string term, string value) =>
        new($"<dt>{Regex.Escape(term)}</dt>\\s*<dd>{Regex.Escape(value)}</dd>", RegexOptions.None, TimeSpan.FromSeconds(1));

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the test, never input.")]
    private static async Task RunAsync(NpgsqlConnection connection, string statement)
    {
        await using var command = new NpgsqlCommand(statement, connection);
        _ = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private static string WithoutAddress(string page) => Regex.Replace(page, "action=\"[^\"]*\"", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(1));
}
