using System.Globalization;
using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>The form filled from a request that is over: who receives it is opened only to whoever typed it, and only after the chain recorded the reading.</summary>
[Trait("Category", "Database")]
public sealed class ExportAskAgainRouteTests
{
    private const string OpenedBy = "SELECT COALESCE(string_agg(actor_person_id || ':' || item_id, ','), '') FROM public.custody_event WHERE step = 'export_request_read'";

    [DatabaseFact]
    public async Task WhoAskedGetsTheRefusedRequestFilledAndSendsItAgain()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var request = await RefusedAsync(world, leavesOut: true);

        var led = Parsed(await world.AnswerAsync(HttpMethod.Get, PageOf(request), curator)).GetElementById("pedir")!.GetAttribute("href")!;
        var filled = await world.AnswerAsync(HttpMethod.Get, led, curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, filled);
        var page = Parsed(filled);
        Assert.Equal((ReleaseCase.Recipient, ReleaseCase.Contract), PartiesOf(page));
        Assert.Equal(TestConditions.Strictest, page.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
        Assert.True(page.QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.LeavesOutField}")!.IsChecked);
        Assert.Equal($"{curator}:{request}", await world.Inner.ScalarAsync(OpenedBy));
        Assert.Equal("1", await world.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_request"));

        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, FieldsOf(page));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, sent);
        var again = long.Parse(await world.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_request"), CultureInfo.InvariantCulture);
        var shown = await world.AnswerAsync(HttpMethod.Get, PageOf(again), world.Inner.Second);

        Assert.Equal("2", await world.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_request"));
        Assert.Equal($"{TestConditions.Strictest}|true", await world.Inner.ScalarAsync($"SELECT concat_ws('|', condition, leaves_out::text) FROM content.export_request WHERE id = {again}"));
        Assert.All([ReleaseCase.Recipient, ReleaseCase.Contract], typed => Assert.Contains(typed, shown.Page, StringComparison.Ordinal));
        AssertUntold(world);
    }

    // The condition asked for before does not cover the material: the form comes back with it chosen, and says why it does not go.
    [DatabaseFact]
    public async Task ConditionOfTheEarlierRequestIsKeptEvenWhenItDoesNotCoverTheSet()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await RefusedAsync(world);
        await RewriteAsync(world, $"condition = '{TestConditions.Middle}'");

        var filled = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), world.Inner.Curator);

        Assert.Equal(TestConditions.Middle, Parsed(filled).QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
        Assert.Contains("O conjunto tem material de condição", filled.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("nada foi pedido", filled.Page, StringComparison.Ordinal);
    }

    // Leaving the stricter material out leaves nothing now, and whoever asks has to see that choice to undo it.
    [DatabaseFact]
    public async Task ChoicesThatStopTheSetByThemselvesStillComeFilledWithWhatStopsIt()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await RefusedAsync(world);
        await RewriteAsync(world, $"condition = '{TestConditions.Middle}', leaves_out = true");

        var filled = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), world.Inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, filled);
        Assert.Contains("O que impede", filled.Page, StringComparison.Ordinal);
        Assert.Equal((ReleaseCase.Recipient, ReleaseCase.Contract), PartiesOf(Parsed(filled)));
        Assert.Equal(TestConditions.Middle, Parsed(filled).QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")!.Value);
        Assert.True(Parsed(filled).QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.LeavesOutField}")!.IsChecked);
    }

    [DatabaseFact]
    public async Task AnotherCuratorGetsTheChoicesButNeverWhoReceivesIt()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await RefusedAsync(world, leavesOut: true);

        var filled = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), world.Inner.Second);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, filled);
        Assert.Equal(("", ""), PartiesOf(Parsed(filled)));
        Assert.True(Parsed(filled).QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.LeavesOutField}")!.IsChecked);
        Assert.Contains("só são copiados para quem fez o pedido", filled.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, filled.Page);
    }

    // The key is read after the earlier request was found and before who receives it is opened, which is when the function is taken.
    [DatabaseFact]
    public async Task FunctionTakenDuringTheReadingOpensNothing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (database, curator) = (world.Inner.Submissions.Database, world.Inner.Curator);
        var request = await RefusedAsync(world);
        world.Key.BeforeNextReading = () => SeededGrants.RevokeAsync(database, curator, SubmissionWorld.NameOf(SubmissionWorld.Domain));

        var answer = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer);
        Assert.Null(world.Key.BeforeNextReading);
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, answer.Page);
    }

    // What stops the first is not mended in it, and the condition of the second is not declared anymore: the set of both is still the one approved.
    [DatabaseTheory]
    [InlineData(TestConditions.Middle, TestConditions.Middle)]
    [InlineData("zqx_retirada", null)]
    public async Task ApprovalThatNothingBringsBackLeadsToTheFormFilled(string condition, string? chosen)
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var request = await AskedAsync(world);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, ApproveOf(request), world.Inner.Second));
        await RewriteAsync(world, $"condition = '{condition}'");

        var led = Parsed(await world.AnswerAsync(HttpMethod.Get, PageOf(request), curator)).GetElementById("pedir")!.GetAttribute("href")!;
        var filled = Parsed(await world.AnswerAsync(HttpMethod.Get, led, curator));

        Assert.Equal(AgainOf(request), led);
        Assert.Equal((ReleaseCase.Recipient, ReleaseCase.Contract), PartiesOf(filled));
        Assert.Equal(chosen, filled.QuerySelector<IHtmlInputElement>($"[name={ReleaseAsked.ConditionField}]:checked")?.Value);
    }

    [DatabaseFact]
    public async Task ApprovalThatExpiredOrWhoseSetChangedIsCopiedAndOneThatHoldsIsNot()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var request = await AskedAsync(world);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, ApproveOf(request), world.Inner.Second));
        var before = await world.Inner.ScalarAsync(Opened);

        var holding = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), curator);
        Assert.Equal(("", ""), PartiesOf(Parsed(holding)));
        Assert.Equal(before, await world.Inner.ScalarAsync(Opened));

        await RewriteAsync(world, $"selection_digest = '{new string('0', 64)}'");
        var changed = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), curator);
        await world.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp()");
        var expired = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), curator);

        Assert.All([changed, expired], page => Assert.Equal((ReleaseCase.Recipient, ReleaseCase.Contract), PartiesOf(Parsed(page))));
    }

    // Still waiting, not there or of another domain: the address answers as the empty form, and nothing is opened.
    [DatabaseFact]
    public async Task RequestThatIsNotOverOrNotReachedGivesTheEmptyForm()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var refused = await RefusedAsync(world);
        var elsewhere = await ReleaseWorld.PersonAsync(world.Inner, "zqx-curadora-de-fora", PersonFunctions.Curation, SubmissionWorld.OtherDomain);
        var waiting = await AskedAsync(world);

        var empty = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.ReleaseNew, curator);
        foreach (var asked in new[] { AgainOf(waiting), AgainOf(999), $"{ScreenPaths.ReleaseNew}?{ReleaseAsked.AgainKey}=zqx" })
        {
            var given = await world.AnswerAsync(HttpMethod.Get, asked, curator);
            Assert.Equal((empty.Status, empty.Page), (given.Status, given.Page));
        }

        var there = await world.AnswerAsync(HttpMethod.Get, AgainOf(refused), elsewhere);
        var none = await world.AnswerAsync(HttpMethod.Get, AgainOf(999), elsewhere);
        Assert.Equal((none.Status, none.Page), (there.Status, there.Page));
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, empty.Page, there.Page);
    }

    // With the opinion out of date there is no form to fill, so who receives it stays closed.
    [DatabaseFact]
    public async Task SetThatCannotBeAskedForOpensNothing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await RefusedAsync(world);
        await world.EmptyOneAsync();

        var stopped = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), world.Inner.Curator);

        Assert.Contains("Parecer desatualizado", stopped.Page, StringComparison.Ordinal);
        Assert.Null(Parsed(stopped).GetElementById(ReleaseAsked.RecipientField));
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, stopped.Page);
    }

    [DatabaseTheory]
    [InlineData(true, "não puderam ser abertos nem copiados")]
    [InlineData(false, "a cadeia de custódia não aceitou o registro da leitura")]
    public async Task ReadingThatFailsCopiesNeitherAndSaysSo(bool isLabelMissing, string told)
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await RefusedAsync(world);
        if (isLabelMissing)
        {
            world.Key.Unloaded = "texto-bruto/1/v1";
        }
        else
        {
            await world.Inner.LoseEveryLinkAsync("export_request_read");
        }

        var filled = await world.AnswerAsync(HttpMethod.Get, AgainOf(request), world.Inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, filled);
        Assert.Contains(told, filled.Page, StringComparison.Ordinal);
        Assert.Equal(("", ""), PartiesOf(Parsed(filled)));
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, filled.Page);
    }

    private static string AgainOf(long request) => $"{ScreenPaths.ReleaseNew}?{ReleaseAsked.AgainKey}={request}";

    private static async Task<long> RefusedAsync(ReleaseWorld world, bool leavesOut = false)
    {
        var request = await AskedAsync(world);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, RefuseOf(request), world.Inner.Second, nameof(ExportRefusalReason.Other)));
        if (leavesOut)
        {
            await RewriteAsync(world, "leaves_out = true");
        }

        return request;
    }

    private static Task RewriteAsync(ReleaseWorld world, string change) => world.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        $"ALTER TABLE content.export_request DISABLE TRIGGER USER; UPDATE content.export_request SET {change}; ALTER TABLE content.export_request ENABLE TRIGGER USER");

    private static IHtmlDocument Parsed(Reply answer) => new HtmlParser().ParseDocument(answer.Page);

    /// <summary>What the form of the page sends as it is.</summary>
    private static Dictionary<string, string> FieldsOf(IHtmlDocument page) => page.QuerySelectorAll<IHtmlInputElement>("form.form input[name]")
        .Where(field => field.Type is not ("radio" or "checkbox") || field.IsChecked)
        .ToDictionary(field => field.Name!, field => field.Value);

    private static (string Recipient, string Contract) PartiesOf(IHtmlDocument page) =>
        (page.QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.RecipientField}")!.Value, page.QuerySelector<IHtmlInputElement>($"#{ReleaseAsked.ContractField}")!.Value);
}
