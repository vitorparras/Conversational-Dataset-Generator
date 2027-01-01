using System.Net;
using System.Text.RegularExpressions;
using Core.Annotation.Suggesting;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The form of annotation posted behind the real gates, recorded by the same way as the route of annotation: what is recorded comes back by the address, what is refused comes back as
/// it was marked, the page sent again records nothing more, and an opening serves only the person and the item it was shown to.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class MarkingFormRouteTests
{
    private const string Rows =
        "SELECT concat_ws('|', replace(categories, E'\\n', ','), coalesce(principal, '-'), coalesce(replace(axis_values, E'\\n', ','), '-'), provenance) FROM content.annotation ORDER BY id";

    private const string Undecided =
        "SELECT concat_ws('|', undecided_reason, coalesce(categories, '-'), coalesce(principal, '-'), coalesce(axis_values, '-'), provenance) FROM content.annotation ORDER BY id";

    private const string MissingPrincipal = "Escolha a principal, ou o empate entre as marcadas.";

    private const string OutOfTheTaxonomy = "o que chegou não cabe na taxonomia em vigor";

    private const string Expired = "O formulário venceu e este envio não gravou nada.";

    private static readonly string[] Three = ["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"];

    [DatabaseFact]
    public async Task ThreeCategoriesWithAPrincipalAreRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var sent = await world.ScreenAsync(world.Item, Marked(opening, Three, "zqx-cat-a1"));

        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Now, opening)), (sent.Status, sent.Location));
        Assert.Equal(["zqx-cat-a,zqx-cat-a1,zqx-cat-b|zqx-cat-a1|zqx-eixo/alto|created"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task MissingPrincipalReturnsTheFormWithTheMarks()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var refused = await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-a", "zqx-cat-b"], principal: null));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(MissingPrincipal, refused.Page, StringComparison.Ordinal);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b", "alto"], CheckedIn(refused.Page));
        Assert.Empty(await world.ReadAsync(Rows));

        // What came back is the same opening, so the correction records on it.
        Assert.Equal(opening, OpeningOf(refused));
        Assert.Equal(HttpStatusCode.SeeOther, (await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-a", "zqx-cat-b"], "zqx-cat-b"))).Status);
        Assert.Equal(["zqx-cat-a,zqx-cat-b|zqx-cat-b|zqx-eixo/alto|created"], await world.ReadAsync(Rows));
    }

    /// <summary>The form given back shows the taxonomy again: an example withheld after the page was opened is not in it, and the marks are.</summary>
    [DatabaseFact]
    public async Task RefusedFormComesBackWithoutTheExampleWithheld()
    {
        const string example = "exemplo sintético zqx um";
        await using var world = await MarkingWorld.CreateAsync();
        var opened = await world.ScreenAsync(world.Item);
        var (submitted, _) = await world.Submissions.SubmitUntilKeptAsync(SubmissionWorld.Messages(("ZQXUM", $"antes {example} depois")));

        var refused = await world.ScreenAsync(world.Item, Marked(OpeningOf(opened), ["zqx-cat-a", "zqx-cat-b"], principal: null));

        Assert.NotNull(submitted.Batch);
        Assert.Contains(example, opened.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["zqx-cat-a", "zqx-cat-b", "alto"], CheckedIn(refused.Page));
        Assert.DoesNotContain(example, refused.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EachOtherFieldMissingIsNamed()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        (IEnumerable<KeyValuePair<string, string>> Sent, string Said)[] cases =
        [
            (Marked(opening, [], principal: null), "Marque pelo menos uma categoria."),
            (Marked(opening, ["zqx-cat-a"], "zqx-cat-b"), "A principal precisa ser uma das categorias marcadas."),
            (Marked(opening, ["zqx-cat-a"], MarkingForm.Tie), "O empate pede pelo menos duas categorias marcadas."),
            (Marked(opening, ["zqx-cat-a"], "zqx-cat-a", axis: null), "Escolha um valor para Eixo ZQX."),
            (Marked(opening, ["zqx-cat-z"], "zqx-cat-z"), OutOfTheTaxonomy),
        ];

        foreach (var (sent, said) in cases)
        {
            var refused = await world.ScreenAsync(world.Item, sent);

            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
            Assert.Contains(said, refused.Page, StringComparison.Ordinal);
        }

        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task NotDecidedIsRecordedWithItsReasonAndNothingElse()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var sent = await world.ScreenAsync(world.Item, NotDecided(Marked(opening, [], principal: null, axis: null), "fora-da-taxonomia"));

        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Now, opening)), (sent.Status, sent.Location));
        Assert.Equal(["fora-da-taxonomia|-|-|-|created"], await world.ReadAsync(Undecided));
    }

    [DatabaseFact]
    public async Task NotDecidedLeavesOutEverythingMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var sent = await world.ScreenAsync(world.Item, NotDecided(Marked(OpeningOf(await world.ScreenAsync(world.Item)), Three, "zqx-cat-b"), "contexto-insuficiente"));

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["contexto-insuficiente|-|-|-|created"], await world.ReadAsync(Undecided));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData("zqx-motivo-inventado")]
    public async Task NotDecidedWithoutAReasonOfTheListReturnsTheForm(string? reason)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var refused = await world.ScreenAsync(world.Item, NotDecided(Marked(opening, ["zqx-cat-a"], "zqx-cat-a"), reason));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("Escolha um motivo da lista.", refused.Page, StringComparison.Ordinal);
        Assert.Equal(["true", "zqx-cat-a", "zqx-cat-a", "alto"], CheckedIn(refused.Page));
        Assert.Equal(opening, OpeningOf(refused));
        Assert.Empty(await world.ReadAsync(Undecided));
    }

    [DatabaseFact]
    public async Task ReasonLeftBehindByTheOptionUnmarkedIsNotRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        List<KeyValuePair<string, string>> fields = [.. Marked(OpeningOf(await world.ScreenAsync(world.Item)), ["zqx-cat-a"], "zqx-cat-a"), new(MarkingForm.ReasonField, "contexto-insuficiente")];

        var sent = await world.ScreenAsync(world.Item, fields);

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["zqx-cat-a|zqx-cat-a|zqx-eixo/alto|created"], await world.ReadAsync(Rows));
        Assert.Equal(["0"], await world.ReadAsync("SELECT count(undecided_reason)::text FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task RepeatedPostRecordsOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        var sent = Marked(opening, Three, "zqx-cat-b");

        var together = await Task.WhenAll(world.ScreenAsync(world.Item, sent), world.ScreenAsync(world.Item, sent));
        var after = await world.ScreenAsync(world.Item, sent);

        Assert.All(together, reply => Assert.Equal(HttpStatusCode.SeeOther, reply.Status));
        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Before, opening)), (after.Status, after.Location));
        Assert.Single(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task SendingTheBrowserAbandonsIsStillRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var sent = Marked(OpeningOf(await world.ScreenAsync(world.Item)), Three, "zqx-cat-b");
        using var leaving = new CancellationTokenSource();

        var abandoned = await SubmissionContention.WhilePendingAsync(
            world.Submissions, () => Record.ExceptionAsync(() => world.ScreenAsync(world.Item, sent, leaving: leaving.Token)).AsTask(), leaving.CancelAsync);

        Assert.IsAssignableFrom<OperationCanceledException>(abandoned);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((await world.ReadAsync(Rows)).Count == 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The sending the browser abandoned was never recorded.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Equal(HttpStatusCode.SeeOther, (await world.ScreenAsync(world.Item, sent)).Status);
        Assert.Single(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task OpeningOfAnotherItemIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, another) = await world.MaterialAsync("document", "zqx-pseudonimizado-c");
        var opening = OpeningOf(await world.ScreenAsync(another));

        var refused = await world.ScreenAsync(world.Item, Marked(opening, Three, "zqx-cat-a"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(Expired, refused.Page, StringComparison.Ordinal);
        Assert.NotEqual(opening, OpeningOf(refused));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task OpeningOfAnotherPersonIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var second = await world.SecondPersonAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var refused = await world.ScreenAsync(world.Item, Marked(opening, Three, "zqx-cat-a"), second);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(Expired, refused.Page, StringComparison.Ordinal);
        Assert.Empty(await world.ReadAsync(Rows));

        // The opening is still good for who it was shown to.
        Assert.Equal(HttpStatusCode.SeeOther, (await world.ScreenAsync(world.Item, Marked(opening, Three, "zqx-cat-a"))).Status);
    }

    [DatabaseFact]
    public async Task OpeningLostInARestartComesBackWithTheMarks()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        world.Restart();

        var refused = await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-b"], "zqx-cat-b"));
        var sent = await world.ScreenAsync(world.Item, Marked(OpeningOf(refused), ["zqx-cat-b"], "zqx-cat-b"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(Expired, refused.Page, StringComparison.Ordinal);
        Assert.Equal(["zqx-cat-b", "zqx-cat-b", "alto"], CheckedIn(refused.Page));
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Single(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task CategoryOfTheNeighbourIsRefusedOnTheScreenAndNotRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync(withTheNeighbour: true);
        var neighbour = world.CategoriesOfTheNeighbour.Except(world.Taxonomy.Categories, StringComparer.Ordinal).First();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));

        var refused = await world.ScreenAsync(world.Item, Marked(opening, [neighbour], neighbour));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(OutOfTheTaxonomy, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(neighbour, refused.Page, StringComparison.Ordinal);
        Assert.Empty(await world.ReadAsync(Rows));
    }

    // A taxonomy comes into force only at a start, which loses the openings: the page of before is told it expired, not that its marks are out of the taxonomy.
    [DatabaseFact]
    public async Task PageOpenedBeforeAnotherTaxonomyCameIntoForceIsToldItExpired()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        await world.BringIntoForceAsync(RehearsalFolders.Second);
        await SeededAssignments.EveryoneAsync(world.Submissions.Database, SubmissionWorld.Domain);
        world.Restart();

        var refused = await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-b"], "zqx-cat-b"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(Expired, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(OutOfTheTaxonomy, refused.Page, StringComparison.Ordinal);
        Assert.Empty(CheckedIn(refused.Page));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task TieIsRecordedWithItsPrincipalDerived()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var sent = await world.ScreenAsync(world.Item, Marked(OpeningOf(await world.ScreenAsync(world.Item)), ["zqx-cat-a", "zqx-cat-b"], MarkingForm.Tie));

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["zqx-cat-a,zqx-cat-b|zqx-cat-a|zqx-eixo/alto|created"], await world.ReadAsync(Rows));
        Assert.Equal(["true"], await world.ReadAsync("SELECT principal_derived::text FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task DomainWithoutAxesIsRecordedWithNone()
    {
        var folder = Directory.CreateTempSubdirectory("zqx-taxonomy-");
        try
        {
            const string Name = "zqx-domain-a.json";
            var rehearsal = await File.ReadAllTextAsync(Path.Combine(TaxonomyFiles.Folder, Name), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, Name), AxesOfTheFile().Replace(rehearsal, "\"axes\": [],"), TestContext.Current.CancellationToken);
            await using var world = await MarkingWorld.CreateAsync(folder.FullName);
            var page = await world.ScreenAsync(world.Item);

            var sent = await world.ScreenAsync(world.Item, Marked(OpeningOf(page), ["zqx-cat-a"], "zqx-cat-a", axis: null));

            Assert.DoesNotContain("Dimensões", page.Page, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
            Assert.Equal(["zqx-cat-a|zqx-cat-a|-|created"], await world.ReadAsync(Rows));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [DatabaseFact]
    public async Task ProvenanceComesFromTheLoadKeptByTheServer()
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = SuggestionMechanism.Exercise;
        var page = await world.ScreenAsync(world.Item);
        Assert.Empty(CheckedIn(page.Page));

        var sent = await world.ScreenAsync(world.Item, Marked(OpeningOf(page), ["zqx-cat-a"], "zqx-cat-a"));

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["zqx-cat-a|zqx-cat-a|zqx-eixo/alto|accepted"], await world.ReadAsync(Rows));
    }

    // The form has no field for the provenance: the one sent goes by the name of the JSON and by the one a field of the form would have.
    [DatabaseFact]
    public Task AcceptanceSentByTheFormWithNothingSuggestedIsIgnored() => ProvenanceIsIgnoredAsync(SuggestionMechanism.None, "accepted", "created");

    [DatabaseFact]
    public Task CreationSentByTheFormOfWhatWasSuggestedIsIgnored() => ProvenanceIsIgnoredAsync(SuggestionMechanism.Exercise, "created", "accepted");

    private static async Task ProvenanceIsIgnoredAsync(SuggestionMechanism mechanism, string forged, string derived)
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = mechanism;
        List<KeyValuePair<string, string>> fields =
            [.. Marked(OpeningOf(await world.ScreenAsync(world.Item)), ["zqx-cat-a"], "zqx-cat-a"), new("provenance", forged), new("procedencia", forged)];

        var sent = await world.ScreenAsync(world.Item, fields);

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal([$"zqx-cat-a|zqx-cat-a|zqx-eixo/alto|{derived}"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task ItemNoLongerAssignedRecordsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        await world.RemoveAssignmentAsync(world.Item);

        var refused = await world.ScreenAsync(world.Item, Marked(opening, Three, "zqx-cat-a"));

        Assert.Equal(HttpStatusCode.NotFound, refused.Status);
        Assert.Empty(await world.ReadAsync(Rows));
    }

    /// <summary>A broken chain and one where others took the link at every attempt end the same: nothing is recorded, and what was marked comes back with the warning to record it again.</summary>
    [DatabaseTheory]
    [InlineData("CE002")]
    [InlineData("40001")]
    public async Task ChainThatRefusesGivesTheFormBackToSendAgain(string sqlState)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        await world.RefuseInTheChainAsync(sqlState: sqlState);

        var refused = await world.ScreenAsync(world.Item, Marked(opening, ["zqx-cat-b"], "zqx-cat-b"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("A anotação não foi gravada. O que você marcou continua aqui; grave de novo em instantes.", refused.Page, StringComparison.Ordinal);
        Assert.Equal(opening, OpeningOf(refused));
        Assert.Equal(["zqx-cat-b", "zqx-cat-b", "alto"], CheckedIn(refused.Page));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task ListSaysNothingWasRecordedWhenOnlyTheAddressSaysSo()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        string[] forged = [$"{ScreenPaths.WorkList}?gravada", $"{ScreenPaths.WorkList}?gravada&antes", $"{ScreenPaths.WorkList}?gravada=zqx-forjada", WorkListScreen.AddressAfter(WorkListScreen.Outcome.Now, opening)];

        foreach (var address in forged)
        {
            var list = await world.ListAsync(address);

            Assert.Equal(HttpStatusCode.OK, list.Status);
            Assert.DoesNotContain(WorkListScreen.RecordedNow, list.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(WorkListScreen.RecordedBefore, list.Page, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task ListSaysWhatBecameOfTheAnnotationAndTheItemIsNoLongerReached()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        var sent = Marked(opening, Three, "zqx-cat-a");

        var plain = await world.ListAsync();
        var now = await world.ListAsync(Assert.IsType<string>((await world.ScreenAsync(world.Item, sent)).Location));
        var again = await world.ListAsync(Assert.IsType<string>((await world.ScreenAsync(world.Item, sent)).Location));
        Reply[] item = [await world.ScreenAsync(world.Item), await world.ScreenAsync(world.Item, mark: $"gravada={opening}"), await world.ScreenAsync(world.Item, mark: "gravada&antes")];

        Assert.Contains(ScreenPaths.MarkingItemOf(world.Item), plain.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(WorkListScreen.RecordedNow, plain.Page, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.RecordedNow, now.Page, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.RecordedBefore, again.Page, StringComparison.Ordinal);
        Assert.All(new[] { now, again }, list => Assert.DoesNotContain(ScreenPaths.MarkingItemOf(world.Item), list.Page, StringComparison.Ordinal));
        Assert.All(item, reply => Assert.Equal(HttpStatusCode.NotFound, reply.Status));
    }

    [DatabaseFact]
    public async Task ConsultingCriteriaAndComingBackKeepsTheOpeningOfTheForm()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        Assert.Equal(HttpStatusCode.NoContent, await world.KeepDraftAsync(world.Item, Marked(opening, ["zqx-cat-a"], "zqx-cat-a")));
        var kept = $"{MaterialText.OpeningKey}={opening}";

        var consulted = await world.CriteriaAsync(world.Item, kept);
        var back = await world.ScreenAsync(world.Item, mark: kept);
        var unknown = await world.ScreenAsync(world.Item, mark: $"{MaterialText.OpeningKey}={new string('0', 64)}");

        Assert.Contains($"href=\"{ScreenPaths.MarkingItemOf(world.Item)}?{kept}\" data-swap=\"texto\"", consulted, StringComparison.Ordinal);
        Assert.Equal((opening, opening), (OpeningOf(new Reply(HttpStatusCode.OK, null, consulted)), OpeningOf(back)));
        Assert.Equal(["zqx-cat-a", "zqx-cat-a", "alto"], CheckedIn(back.Page));
        Assert.DoesNotContain(new string('0', 64), unknown.Page, StringComparison.Ordinal);
        Assert.NotEqual(opening, OpeningOf(unknown));
    }

    [DatabaseFact]
    public async Task ConsultingAndSearchingTheGlossaryKeepsTheOpeningOfTheForm()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item));
        Assert.Equal(HttpStatusCode.NoContent, await world.KeepDraftAsync(world.Item, Marked(opening, ["zqx-cat-a"], "zqx-cat-a")));
        var kept = $"{MaterialText.OpeningKey}={opening}";

        string[] shown = [await world.GlossaryAsync(world.Item, kept), await world.GlossaryAsync(world.Item, "", ("zqx-buscado", opening))];

        Assert.All(shown, page =>
        {
            Assert.Contains($"href=\"{ScreenPaths.MarkingItemOf(world.Item)}?{kept}\" data-swap=\"texto\"", page, StringComparison.Ordinal);
            Assert.Equal(opening, OpeningOf(new Reply(HttpStatusCode.OK, null, page)));
            Assert.Equal(["zqx-cat-a", "zqx-cat-a", "alto"], CheckedIn(page));
        });
        Assert.Contains("Nenhum verbete com “zqx-buscado”.", shown[1], StringComparison.Ordinal);
    }

    private static List<KeyValuePair<string, string>> Marked(string opening, IEnumerable<string> categories, string? principal, string? axis = "alto")
    {
        List<KeyValuePair<string, string>> fields = [new(MaterialText.ActKey, MarkingForm.RecordAct), new(MarkingForm.OpeningField, opening)];
        fields.AddRange(categories.Select(category => new KeyValuePair<string, string>(MarkingForm.ChoiceField, category)));
        if (principal is not null)
        {
            fields.Add(new(MarkingForm.PrincipalField, principal));
        }

        if (axis is not null)
        {
            fields.Add(new(MarkingForm.AxisFieldOf("zqx-eixo"), axis));
        }

        return fields;
    }

    /// <summary>The fields given with the option of not deciding marked, and the reason when there is one.</summary>
    private static List<KeyValuePair<string, string>> NotDecided(List<KeyValuePair<string, string>> fields, string? reason)
    {
        fields.Add(new(MarkingForm.UndecidedField, "true"));
        if (reason is not null)
        {
            fields.Add(new(MarkingForm.ReasonField, reason));
        }

        return fields;
    }

    private static string OpeningOf(Reply reply) => Assert.Single(Opening().Matches(reply.Page)).Groups[1].Value;

    /// <summary>The value of every box and option of the form that comes checked, in the order of the page.</summary>
    private static IEnumerable<string> CheckedIn(string page) =>
        Choices().Matches(page[page.IndexOf($"id=\"{MarkingForm.Id}\"", StringComparison.Ordinal)..]).Select(choice => choice.Value).Where(choice => choice.Contains(" checked", StringComparison.Ordinal)).Select(choice => ValueIn().Match(choice).Groups[1].Value);

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("<input[^>]*type=\"(?:checkbox|radio)\"[^>]*>")]
    private static partial Regex Choices();

    [GeneratedRegex(" value=\"([^\"]*)\"")]
    private static partial Regex ValueIn();

    [GeneratedRegex("\"axes\": \\[.*?\\r?\\n  \\],", RegexOptions.Singleline)]
    private static partial Regex AxesOfTheFile();
}
