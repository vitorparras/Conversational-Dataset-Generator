using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The draft of the form of annotation sent behind the real gates: what was marked comes back to who marked it, said to be a draft, and to nobody else; what the taxonomy does not have
/// is not kept; and an item that is not of the person answers as an address that does not exist.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class MarkingDraftRouteTests
{
    private const string Rows = "SELECT count(*)::text FROM content.annotation_draft";

    private const string Annotations = "SELECT categories FROM content.annotation ORDER BY id";

    private const string NotArrived = "As últimas marcas ainda não chegaram; recarregue.";

    private const string Kept = "SELECT concat_ws('|', undecided, undecided_reason, categories, principal, principal_tied, axis_values) FROM content.annotation_draft";

    private static readonly string[] Two = ["zqx-cat-a", "zqx-cat-b"];

    [DatabaseFact]
    public async Task DraftComesBackMarkedAndSaysItIsNotRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), Two, "zqx-cat-b", "alto");

        var status = await world.KeepDraftAsync(world.Item, fields);
        var page = (await world.ScreenAsync(world.Item)).Page;

        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b", "zqx-cat-b", "alto"], CheckedIn(page));
        Assert.Contains(MarkingForm.Draft, page, StringComparison.Ordinal);
        Assert.Contains("ainda não foi gravado", page, StringComparison.Ordinal);
        Assert.Equal(["0"], await world.ReadAsync("SELECT count(*)::text FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task OptionOfNotDecidingAndItsReasonComeBack()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var reason = world.Taxonomy.Reason;
        var fields = Marked(await OpeningAsync(world), [], principal: null, axis: null);
        fields.Add(new(MarkingForm.UndecidedField, "true"));
        fields.Add(new(MarkingForm.ReasonField, reason));

        _ = await world.KeepDraftAsync(world.Item, fields);

        Assert.Equal(["true", reason], CheckedIn((await world.ScreenAsync(world.Item)).Page));
    }

    [DatabaseFact]
    public async Task TieComesBack()
    {
        await using var world = await MarkingWorld.CreateAsync();

        _ = await world.KeepDraftAsync(world.Item, Marked(await OpeningAsync(world), Two, MarkingForm.Tie, axis: null));

        Assert.Equal(["zqx-cat-a", "zqx-cat-b", MarkingForm.Tie], CheckedIn((await world.ScreenAsync(world.Item)).Page));
    }

    [DatabaseFact]
    public async Task DraftOfAnotherIsNotInThePage()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var other = await world.SecondPersonAsync();
        _ = await world.KeepDraftAsync(world.Item, Marked(await OpeningAsync(world), Two, "zqx-cat-a", "alto"));

        var page = (await world.ScreenAsync(world.Item, person: other)).Page;

        Assert.Contains($"id=\"{MarkingForm.Id}\"", page, StringComparison.Ordinal);
        Assert.Empty(CheckedIn(page));
        Assert.DoesNotContain(MarkingForm.Draft, page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WhatTheTaxonomyDoesNotHaveIsNotKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), ["zqx-cat-a", "zqx-plantada"], "zqx-plantada", "zqx-plantada");
        fields.Add(new(MarkingForm.ReasonField, "zqx-plantada"));

        var status = await world.KeepDraftAsync(world.Item, fields);

        Assert.Equal((HttpStatusCode.NoContent, "f|zqx-cat-a|f"), (status, await world.ReadDraftsAsync(Kept)));
    }

    [DatabaseFact]
    public async Task DraftWithEverythingUnmarkedSaysNothingOnThePage()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = await OpeningAsync(world);
        _ = await world.KeepDraftAsync(world.Item, Marked(opening, Two, "zqx-cat-a", "alto"));

        _ = await world.KeepDraftAsync(world.Item, Marked(opening, [], principal: null, axis: null));
        var page = (await world.ScreenAsync(world.Item)).Page;

        Assert.Empty(CheckedIn(page));
        Assert.DoesNotContain(MarkingForm.Draft, page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ItemOutOfReachAnswersAsAnAddressThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), Two, "zqx-cat-a", "alto");
        var unassigned = await world.ItemNotAssignedAsync();

        var answers = new List<HttpStatusCode>();
        foreach (var item in new[] { unassigned, world.OtherItem, 999_999, 0 })
        {
            answers.Add(await world.KeepDraftAsync(item, fields));
        }

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer));
        Assert.Equal("0", await world.ReadDraftsAsync(Rows));
    }

    [DatabaseFact]
    public async Task SendingThatArrivesAfterTheRecordingKeepsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), Two, "zqx-cat-a", "alto");
        _ = await world.KeepDraftAsync(world.Item, fields);
        var recorded = await world.ScreenAsync(world.Item, fields);

        var late = await world.KeepDraftAsync(world.Item, fields);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.NoContent), (recorded.Status, late));
        Assert.Equal("0", await world.ReadDraftsAsync(Rows));
    }

    // The page gave up the older one, which the network delivered last.
    [DatabaseFact]
    public async Task SendingThatArrivesAfterALaterOneOfItsPageLeavesTheLaterOne()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = await OpeningAsync(world);

        var newer = await world.KeepDraftAsync(world.Item, Numbered(2, Marked(opening, Two, "zqx-cat-b", "alto")));
        var older = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(opening, ["zqx-cat-a"], "zqx-cat-a", axis: null)));

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (newer, older));
        Assert.Equal("f|zqx-cat-a\nzqx-cat-b|zqx-cat-b|f|zqx-eixo/alto", await world.ReadDraftsAsync(Kept));
    }

    [DatabaseFact]
    public async Task SendingsInTheirOrderLeaveTheLastOne()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = await OpeningAsync(world);

        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(opening, Two, "zqx-cat-b", "alto")));
        _ = await world.KeepDraftAsync(world.Item, Numbered(2, Marked(opening, ["zqx-cat-a"], "zqx-cat-a", axis: null)));

        Assert.Equal("f|zqx-cat-a|zqx-cat-a|f", await world.ReadDraftsAsync(Kept));
    }

    // The page that answers the form refused keeps its opening and counts its own sendings from the start.
    [DatabaseFact]
    public async Task SendingOfThePageThatFollowsAFormRefusedIsKeptWhateverItsNumber()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = await OpeningAsync(world);
        _ = await world.KeepDraftAsync(world.Item, Numbered(9, Marked(opening, Two, "zqx-cat-b", "alto")));
        var refused = await world.ScreenAsync(world.Item, Marked(opening, Two, principal: null, axis: "alto"));

        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(opening, ["zqx-cat-a"], "zqx-cat-a", axis: null), "zqx-outra"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal("f|zqx-cat-a|zqx-cat-a|f", await world.ReadDraftsAsync(Kept));
    }

    // The page was loaded again before the network delivered what the one before had sent.
    [DatabaseFact]
    public async Task PageLoadedAgainWaitsForTheLastSendingOfTheOneBefore()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var shown = await world.ScreenAsync(world.Item);
        var fields = Numbered(1, Marked(OpeningOf(shown), ["zqx-cat-a"], "zqx-cat-a", "alto"));

        var loading = world.ReloadAsync(world.Item, CookieOf(shown, "zqx-pagina:1"));
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        var waited = !loading.IsCompleted;
        _ = await world.KeepDraftAsync(world.Item, fields);
        var page = (await loading).Page;
        var again = (await world.ReloadAsync(world.Item, CookieOf(shown, "zqx-pagina:1"))).Page;

        Assert.True(waited);
        Assert.Equal(["zqx-cat-a", "zqx-cat-a", "alto"], CheckedIn(page));
        Assert.Equal(CheckedIn(page), CheckedIn(again));
        Assert.DoesNotContain(NotArrived, page + again, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task PageLoadedWithoutTheLastMarksSaysSoAndWhatItMarksIsJoinedToThem()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var shown = await world.ScreenAsync(world.Item);
        var before = OpeningOf(shown);
        var loaded = await world.ReloadAsync(world.Item, CookieOf(shown, "zqx-pagina:1"));
        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(before, ["zqx-cat-a"], "zqx-cat-a", "alto")));

        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(OpeningOf(loaded), ["zqx-cat-b"], "zqx-cat-b", axis: null), "zqx-outra"));

        Assert.Contains(NotArrived, loaded.Page, StringComparison.Ordinal);
        Assert.Empty(CheckedIn(loaded.Page));
        Assert.Equal("f|zqx-cat-a\nzqx-cat-b|zqx-cat-b|f|zqx-eixo/alto", await world.ReadDraftsAsync(Kept));
    }

    // The server forgets the sendings with the restart, and the one the cookie names would never arrive.
    [DatabaseFact]
    public async Task PageAfterARestartDoesNotWaitForAnOldSend()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var left = CookieOf(await world.ScreenAsync(world.Item), "zqx-pagina:1");
        var before = (await world.ReloadAsync(world.Item, left)).Page;

        world.Restart();
        var after = (await world.ReloadAsync(world.Item, left)).Page;

        Assert.Contains(NotArrived, before, StringComparison.Ordinal);
        Assert.DoesNotContain(NotArrived, after, StringComparison.Ordinal);
    }

    // The cookie one person left in the browser names a sending the page of the next who enters in it does not wait for.
    [DatabaseFact]
    public async Task PageOfAnotherPersonInTheSameBrowserSaysNothingOfTheMarksOfTheOneBefore()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var other = await world.SecondPersonAsync();
        var left = CookieOf(await world.ScreenAsync(world.Item), "zqx-pagina:1");

        var own = (await world.ReloadAsync(world.Item, left)).Page;
        var page = (await world.ReloadAsync(world.Item, left, other)).Page;

        Assert.Contains(NotArrived, own, StringComparison.Ordinal);
        Assert.DoesNotContain(NotArrived, page, StringComparison.Ordinal);
        Assert.NotEqual(CookieOf(await world.ScreenAsync(world.Item), "zqx-pagina:1"), CookieOf(await world.ScreenAsync(world.Item, person: other), "zqx-pagina:1"));
    }

    // The same form sent again by a reload of the answer records nothing either: it never showed the marks that came.
    [DatabaseFact]
    public async Task FormThatDidNotShowTheMarksOfAnotherPageIsGivenBackWithThemAndRecordedWhenSentAgain()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var before = await OpeningAsync(world);
        var loaded = await OpeningAsync(world);
        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(before, ["zqx-cat-a"], "zqx-cat-a", "alto")));
        var fields = Marked(loaded, ["zqx-cat-b"], "zqx-cat-b", "alto");

        var first = await world.ScreenAsync(world.Item, fields);
        var same = await world.ScreenAsync(world.Item, fields);
        var recorded = await world.ReadAsync(Annotations);
        var second = await world.ScreenAsync(world.Item, Marked(OpeningOf(first), Two, "zqx-cat-b", "alto"));

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.SeeOther), (first.Status, same.Status, second.Status));
        Assert.Contains("chegaram marcas de outra página deste item", first.Page, StringComparison.Ordinal);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b", "zqx-cat-b", "alto"], CheckedIn(first.Page));
        Assert.Empty(recorded);
        Assert.Equal(["zqx-cat-a\nzqx-cat-b"], await world.ReadAsync(Annotations));
    }

    // The annotation is in the database before anything in the server counts it as recorded.
    [DatabaseFact]
    public async Task LateSendingBringsNoDraftBackOnceTheDatabaseHasTheAnnotation()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), ["zqx-cat-a"], "zqx-cat-a", "alto");
        _ = await world.KeepDraftAsync(world.Item, Numbered(2, fields));
        _ = await world.PostAsync(world.Item, world.Taxonomy.Label(world.Taxonomy.First));

        var late = await world.KeepDraftAsync(world.Item, Numbered(1, fields));
        var left = await world.ReadDraftsAsync(Rows);
        var newer = await world.KeepDraftAsync(world.Item, Numbered(3, fields));

        _ = Assert.Single(await world.ReadAsync(Annotations));
        Assert.Equal((HttpStatusCode.NoContent, "0"), (late, left));
        Assert.Equal((HttpStatusCode.NotFound, "0"), (newer, await world.ReadDraftsAsync(Rows)));
    }

    [DatabaseFact]
    public async Task RecordingIsAnsweredWhileASlowSendingOfTheItemIsAhead()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = await OpeningAsync(world);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = world.Opened.KeepingAsync(SubmissionWorld.Person, world.Item, () => release.Task);

        var recorded = await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-a"], "zqx-cat-a", "alto")).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.SeeOther, false), (recorded.Status, slow.IsCompleted));
        release.SetResult(true);
        Assert.True(await slow);
    }

    [DatabaseFact]
    public async Task FormRefusedStaysAsTheDraft()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var refused = await world.ScreenAsync(world.Item, Marked(await OpeningAsync(world), Two, principal: null, axis: "alto"));
        var page = (await world.ScreenAsync(world.Item)).Page;

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b", "alto"], CheckedIn(page));
        Assert.Contains(MarkingForm.Draft, page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DraftOfAnOpeningLostInARestartIsStillKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), Two, "zqx-cat-a", "alto");
        world.Restart();

        var status = await world.KeepDraftAsync(world.Item, fields);

        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal("1", await world.ReadDraftsAsync(Rows));
    }

    // Neither the openings nor what stood of the draft are remembered: only the database has the marks of the other page.
    [DatabaseFact]
    public async Task SendingAfterARestartTakesNoMarkOfAnotherPageAway()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (one, other) = (await OpeningAsync(world), await OpeningAsync(world));
        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(other, ["zqx-cat-a"], "zqx-cat-a", "alto"), "zqx-outra"));
        world.Restart();

        _ = await world.KeepDraftAsync(world.Item, Numbered(1, Marked(one, ["zqx-cat-b"], "zqx-cat-b", axis: null)));

        Assert.Equal("f|zqx-cat-a\nzqx-cat-b|zqx-cat-b|f|zqx-eixo/alto", await world.ReadDraftsAsync(Kept));
    }

    [DatabaseFact]
    public async Task DraftReopenedUnderAnotherVersionOfTheTaxonomyComesBackWithoutTheValueAndTheReasonItDoesNotHave()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var fields = Marked(await OpeningAsync(world), Two, "zqx-cat-a", "alto");
        fields.Add(new(MarkingForm.UndecidedField, "true"));
        fields.Add(new(MarkingForm.ReasonField, world.Taxonomy.Reason));
        var status = await world.KeepDraftAsync(world.Item, fields);
        var kept = await world.ReadDraftsAsync(Kept);

        // The campaign closed and none after it: the item is still of the person, and the version is another.
        var second = await world.StartAsync(new RehearsalTaxonomy(RehearsalFolders.Second).Folder);
        var page = (await world.ScreenAsync(world.Item)).Page;

        Assert.Equal(CheckStatus.Passed, second.Status);
        Assert.Equal((HttpStatusCode.NoContent, "t|fora-da-taxonomia|zqx-cat-a\nzqx-cat-b|zqx-cat-a|f|zqx-eixo/alto"), (status, kept));
        Assert.Equal(["true"], CheckedIn(page));
        Assert.Contains(MarkingForm.Draft, page, StringComparison.Ordinal);
    }

    private static List<KeyValuePair<string, string>> Marked(string opening, IEnumerable<string> categories, string? principal, string? axis)
    {
        List<KeyValuePair<string, string>> fields = [new(MarkingForm.OpeningField, opening), .. categories.Select(category => new KeyValuePair<string, string>(MarkingForm.ChoiceField, category))];
        if (principal is not null)
        {
            fields.Add(new(MarkingForm.PrincipalField, principal));
        }

        if (axis is not null)
        {
            fields.Add(new(MarkingForm.AxisFieldOf("zqx-eixo"), axis));
        }

        fields.Add(new(MaterialText.ActKey, MarkingForm.RecordAct));
        return fields;
    }

    private static List<KeyValuePair<string, string>> Numbered(int order, List<KeyValuePair<string, string>> fields, string page = "zqx-pagina") =>
        [.. fields, new(MarkingForm.OrderField, $"{page}:{order}")];

    private static async Task<string> OpeningAsync(MarkingWorld world) => OpeningOf(await world.ScreenAsync(world.Item));

    private static string OpeningOf(Reply reply) => Assert.Single(Opening().Matches(reply.Page)).Groups[1].Value;

    /// <summary>The cookie the page would write as it sends the draft at the place given.</summary>
    private static string CookieOf(Reply reply, string place) => $"{Assert.Single(DraftCookieName().Matches(reply.Page)).Groups[1].Value}={place}";

    /// <summary>The value of every box and option of the form that comes checked, in the order of the page.</summary>
    private static IEnumerable<string> CheckedIn(string page) =>
        Choices().Matches(page[page.IndexOf($"id=\"{MarkingForm.Id}\"", StringComparison.Ordinal)..])
            .Select(choice => choice.Value)
            .Where(choice => choice.Contains(" checked", StringComparison.Ordinal))
            .Select(choice => ValueIn().Match(choice).Groups[1].Value);

    [GeneratedRegex("data-draft-cookie=\"(__Host-rascunho-[0-9a-f]{32})\"")]
    private static partial Regex DraftCookieName();

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("<input[^>]*type=\"(?:checkbox|radio)\"[^>]*>")]
    private static partial Regex Choices();

    [GeneratedRegex(" value=\"([^\"]*)\"")]
    private static partial Regex ValueIn();
}
