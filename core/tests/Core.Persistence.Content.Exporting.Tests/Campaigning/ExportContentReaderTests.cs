using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the files of an export are made of is gathered from one snapshot, and no text leaves the reader before the chain took the events of its block.</summary>
[Trait("Category", "Database")]
public sealed class ExportContentReaderTests
{
    private const string Text = "pseudonimizado zqx";
    private const string Step = "pseudonymized_text_read";

    // The events, the writings they came in, the items they are of and the people who acted.
    private const string Events =
        "SELECT concat_ws('|', count(*), count(DISTINCT xmin::text), count(DISTINCT item_id), count(actor_person_id)) FROM public.custody_event WHERE step = '" + Step + "'";

    private const string MapStep = "reversal_entries_read";
    private const string Original = "original sintetico zqx";
    private const string OtherOriginal = "outro original zqx";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WhatIsWrittenMeanwhileDoesNotMixTwoStates()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, After(async () =>
        {
            _ = await ready.ReadAsync(3, ready.World.First);
            await ready.EmptyAsync(0);
        }));
        var later = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Equal([Text, Text, Text, Text], gathered.Items.Select(item => item.Text));
        Assert.Equal(6, gathered.Readings.Count);
        Assert.Equal(ContentReadOutcome.Emptied, later.Reason);
    }

    [DatabaseFact]
    public async Task ReadingsEnterTheChainInGroups()
    {
        await using var ready = await CreateAsync(items: 501);
        var campaign = (await ready.OpenAsync()).Id;

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign);

        Assert.Equal(501, gathered.Items.Count(item => item.Text == Text));
        Assert.Equal("501|2|501|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task TextsKeptClosedLeaveTheRestAsItIsAndEnterNoEvent()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        await ReversalReveals.RefuseInTheChainAsync(ready.World.Content, Step);

        var closed = await ExportGathered.ContentAsync(ready.World, campaign, facts => ExportGathered.Everything(facts) with { KeepsTextsClosed = true });

        Assert.Equal(await CodesAsync(ready), closed.Items.Select(item => item.Code));
        Assert.All(closed.Items, item => Assert.Empty(item.Text));
        Assert.Equal(6, closed.Readings.Count);
        Assert.Empty(closed.Names);
    }

    [DatabaseFact]
    public async Task TextsKeptClosedOpenOnlyTheMapsOfTheItemsAskedFor()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var asked = (await CodesAsync(ready))[1];

        var closed = await ExportGathered.ContentAsync(
            ready.World, campaign, facts => ExportGathered.Everything(facts) with { KeepsTextsClosed = true, OpensNamesOf = code => code == asked });

        Assert.Equal([Original], Assert.Single(closed.Names, one => one.Key == asked).Value);
        Assert.Single(closed.Names);
        Assert.All(closed.Items, item => Assert.Empty(item.Text));
        Assert.Equal((1L, 0L), (await ReversalReveals.CountOfStepAsync(ready.World.Content, MapStep), await ReversalReveals.CountOfStepAsync(ready.World.Content, Step)));
    }

    [DatabaseFact]
    public async Task NoTextLeavesWhenTheChainRefuses()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseInTheChainAsync(ready.World.Content, Step);

        var gathering = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Null(gathering.Content);
        Assert.Equal((await CodesAsync(ready))[0], gathering.Unread);
        Assert.Equal(ContentReadOutcome.NotRecorded, gathering.Reason);
        Assert.Equal("0|0|0|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task TextsOfTheFirstBlockStayInWhenTheChainRefusesTheSecond()
    {
        await using var ready = await CreateAsync(items: 501);
        var campaign = (await ready.OpenAsync()).Id;
        await AtTheEventOfTheLastAsync(ready, "RAISE EXCEPTION 'broken' USING ERRCODE = 'CE002'");

        var gathering = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Equal(new ExportGathering { Unread = (await CodesAsync(ready))[500], Reason = ContentReadOutcome.NotRecorded }, gathering);
        Assert.Equal("500|1|500|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task TextsOfTheFirstBlockStayInWhenTheReadingIsCancelledInTheSecond()
    {
        await using var ready = await CreateAsync(items: 501);
        var campaign = (await ready.OpenAsync()).Id;
        await AtTheEventOfTheLastAsync(ready, "PERFORM pg_advisory_xact_lock(970)");
        await using var holder = new NpgsqlConnection(ready.World.Content.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        _ = await AnswerAsync(new NpgsqlCommand("SELECT pg_advisory_lock(970)", holder));
        using var cancelling = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var gathering = new ExportContentReader(ready.World.Content.DataSource, ready.World.Content.Reader).GatherAsync(1, campaign, ExportGathered.Everything, cancelling.Token);
        await WaitingAsync(holder, gathering);
        await cancelling.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gathering.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.Equal("500|1|500|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ItemWithoutItsTextStopsEverythingByItsCode()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.EmptyAsync(2);

        var gathering = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Equal(new ExportGathering { Unread = (await CodesAsync(ready))[2], Reason = ContentReadOutcome.Emptied }, gathering);
        Assert.Equal("0|0|0|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseTheory]
    [InlineData("sanitized_text = NULL, sanitization_version = NULL, sanitization_trail = NULL, sanitization_counts = NULL, sanitization_untreated = NULL", ContentReadOutcome.Withheld)]
    [InlineData("pseudonymized_text = NULL", ContentReadOutcome.Empty)]
    public async Task ItemWithoutItsVersionOrItsTextLeavesOnlyWithoutText(string lost, ContentReadOutcome reason)
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var codes = await CodesAsync(ready);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET " + lost + " WHERE id = @item; ALTER TABLE content.item_text ENABLE TRIGGER USER", ("item", ready.Items[2]));

        var whole = await ExportGathered.AskAsync(ready.World, campaign);
        var events = await ready.World.Content.ScalarAsync(Events);
        var undecidable = await ExportGathered.ContentAsync(ready.World, campaign, _ => new ExportChoice([codes[0]], [codes[2]]));

        Assert.Equal((new ExportGathering { Unread = codes[2], Reason = reason }, "0|0|0|0"), (whole, events));
        Assert.Equal([codes[0]], undecidable.Items.Select(item => item.Code));
    }

    [DatabaseFact]
    public async Task NothingIsReadWhenNothingMayLeaveOrThereIsNoSuchCampaign()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        var refused = await ExportGathered.AskAsync(ready.World, campaign, _ => null);
        var unknown = await ExportGathered.AskAsync(ready.World, campaign + 100);

        Assert.Equal((new ExportGathering(), new ExportGathering()), (refused, unknown));
        Assert.Equal("0|0|0|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task OnlyWhatWasChosenIsGatheredAndTheUndecidableGoesWithoutItsText()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        var codes = await CodesAsync(ready);

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, _ => new ExportChoice([codes[0]], [codes[1]]));

        Assert.Equal([codes[0]], gathered.Items.Select(item => item.Code));
        Assert.Equal([codes[0], codes[0], codes[1], codes[1]], gathered.Readings.Select(reading => reading.Item));
        Assert.Equal(new[] { codes[0], codes[1] }.Order(StringComparer.Ordinal), gathered.Batches.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(4, gathered.Campaign.Drawn.Count);
        Assert.Equal("1|1|1|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task SecondGatheringWaitsForTheFirstAndHoldsNoConnection()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await AtTheEventOfTheLastAsync(ready, "PERFORM pg_advisory_xact_lock(970)");
        await using var holder = new NpgsqlConnection(ready.World.Content.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        _ = await AnswerAsync(new NpgsqlCommand("SELECT pg_advisory_lock(970)", holder));
        await using var source = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(ready.World.Content.Database.AppConnectionString) { ApplicationName = "zqx-segunda" }.ConnectionString);
        var chosen = false;

        var first = ExportGathered.AskAsync(ready.World, campaign);
        await WaitingAsync(holder, first);
        var second = new ExportContentReader(source, ready.World.Content.Reader).GatherAsync(
            1,
            campaign,
            facts =>
            {
                chosen = true;
                return ExportGathered.Everything(facts);
            },
            Token);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
        await using var connected = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE application_name = 'zqx-segunda'", holder);
        await using var letting = new NpgsqlCommand("SELECT pg_advisory_unlock(970)", holder);
        var meanwhile = (chosen, await AnswerAsync(connected));
        _ = await AnswerAsync(letting);
        var both = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal((false, 0L), meanwhile);
        Assert.True(chosen);
        Assert.All(both, gathering => Assert.Equal(4, gathering.Content!.Items.Count));
    }

    [DatabaseFact]
    public async Task MapsEnterTheChainAndEachCommentIsNamedOnlyByItsOwn()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await AddNeighbourAsync(ready);

        var names = (await ExportGathered.ContentAsync(ready.World, campaign)).Names;

        Assert.Equal((await CodesAsync(ready)).Order(StringComparer.Ordinal), names.Keys.Order(StringComparer.Ordinal));
        Assert.All(names.Values, originals => Assert.Equal([Original], originals));
        Assert.Equal("4|1|4|0", await ready.World.Content.ScalarAsync(Events.Replace(Step, MapStep, StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task ItemOfAConversationIsNamedByEveryMapOfTheMaterialEvenOfAnItemThatDoesNotLeave()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await AddNeighbourAsync(ready);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET declared_form = 'conversation' "
            + "WHERE id = (SELECT batch_id FROM content.item_text WHERE id = @item); ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER",
            ("item", ready.Items[0]));

        var names = (await ExportGathered.ContentAsync(ready.World, campaign)).Names;

        var codes = await CodesAsync(ready);
        Assert.Equal(new[] { Original, OtherOriginal }.Order(StringComparer.Ordinal), names[codes[0]].Order(StringComparer.Ordinal));
        Assert.Equal([Original], names[codes[2]]);
        Assert.Equal(4, names.Count);
    }

    [DatabaseFact]
    public async Task MapThatDoesNotOpenLeavesItsItemWithoutNamesAndOneThatHasNoMapHasNone()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.reversal_map DISABLE TRIGGER ALL; "
            + "UPDATE content.reversal_map SET entries = set_byte(entries, length(entries) - 1, get_byte(entries, length(entries) - 1) # 1) WHERE item_id = @broken; "
            + "DELETE FROM content.reversal_map WHERE item_id = @none; ALTER TABLE content.reversal_map ENABLE TRIGGER ALL",
            ("broken", ready.Items[0]),
            ("none", ready.Items[1]));

        var names = (await ExportGathered.ContentAsync(ready.World, campaign)).Names;

        var codes = await CodesAsync(ready);
        Assert.Equal(codes.Skip(1).Order(StringComparer.Ordinal), names.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(names[codes[1]]);
        Assert.Equal([Original], names[codes[2]]);
    }

    [DatabaseFact]
    public async Task NothingLeavesWhenTheChainRefusesTheMaps()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseInTheChainAsync(ready.World.Content, MapStep);

        var refused = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => ExportGathered.AskAsync(ready.World, campaign));

        Assert.Equal("A leitura dos mapas não entrou na cadeia de custódia; nenhum foi aberto.", refused.Message);
        Assert.Equal(0L, await ReversalReveals.CountOfStepAsync(ready.World.Content, MapStep));
    }

    // The map with the header changed is refused before the chain is asked, so of the four only the other three are not recorded.
    [DatabaseFact]
    public async Task NothingLeavesWhenTheChainRefusesTheMapsAndOneOfThemWasAlreadyRefused()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.reversal_map DISABLE TRIGGER ALL; UPDATE content.reversal_map SET entries = set_byte(entries, 0, get_byte(entries, 0) # 1) WHERE item_id = @broken; "
            + "ALTER TABLE content.reversal_map ENABLE TRIGGER ALL",
            ("broken", ready.Items[0]));
        var whole = (await ExportGathered.ContentAsync(ready.World, campaign)).Names;
        var recorded = await ReversalReveals.CountOfStepAsync(ready.World.Content, MapStep);
        await ReversalReveals.RefuseInTheChainAsync(ready.World.Content, MapStep);

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => ExportGathered.AskAsync(ready.World, campaign));

        Assert.Equal((3, 3L, 3L), (whole.Count, recorded, await ReversalReveals.CountOfStepAsync(ready.World.Content, MapStep)));
    }

    // Another item in the material of the first one, out of the campaign, whose map holds another original.
    private static async Task AddNeighbourAsync(MeasurementCase ready)
    {
        var batch = (long)(await ready.World.Content.OwnerInDomainAsync(1, "SELECT batch_id FROM content.item_text WHERE id = @item", ("item", ready.Items[0])))!;
        var texts = ItemTexts.Of("bruto zqx", "sanitizado zqx", Text) with { Map = [new NewMapEntry(ItemTexts.Marker(), OtherOriginal, false, OccurrenceDestination.Pseudonymize)] };
        Assert.NotNull((await ready.World.Content.Writer.Inner.AddPseudonymizedItemAsync(1, batch, texts, Token)).ItemId);
    }

    // What the chain does when the event of the last item, alone in the second block when there is one, reaches it.
    private static Task AtTheEventOfTheLastAsync(MeasurementCase ready, string does) => ready.World.Content.Database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_at_the_last() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN {does}; RETURN NEW; END $f$; "
        + $"CREATE TRIGGER zqx_at_the_last BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = '{Step}' AND NEW.item_id = {ready.Items[^1]}) "
        + "EXECUTE FUNCTION public.zqx_at_the_last()");

    // Until the reading waits for the lock the test holds, or thirty seconds go.
    private static async Task WaitingAsync(NpgsqlConnection holder, Task gathering)
    {
        for (var tries = 0; tries < 300 && !gathering.IsCompleted; tries++)
        {
            if (await AnswerAsync(new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND objid = 970 AND NOT granted", holder)) is 1L)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
        }

        Assert.Fail("The reading never reached the event of the last item.");
    }

    private static async Task<object?> AnswerAsync(NpgsqlCommand command)
    {
        await using var taken = command;
        return await taken.ExecuteScalarAsync(Token);
    }

    // The rule answers at once, so the writing is waited for here, off the context of the test.
    private static ExportChoosing After(Func<Task> write) => facts =>
    {
        Task.Run(write, Token).GetAwaiter().GetResult();
        return ExportGathered.Everything(facts);
    };

    private static async Task<MeasurementCase> CreateAsync(int items = 4)
    {
        var ready = await MeasurementCase.CreateAsync(items);
        await ExportGathered.GiveTheTextAsync(ready.World);
        return ready;
    }

    private static async Task<IReadOnlyList<string>> CodesAsync(MeasurementCase ready)
    {
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        return [.. ready.Items.Select(item => codes[item])];
    }
}
