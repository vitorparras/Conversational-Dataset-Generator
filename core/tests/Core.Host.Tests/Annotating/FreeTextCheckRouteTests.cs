using System.Net;
using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The check of personal data in the free text of the glossary and of the criteria, behind the real gates and the real routes: what looks like a name is refused by its field and its kind,
/// a confirmation is worth for the text shown alone and enters the chain without it, and with the service stopped nothing is recorded.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class FreeTextCheckRouteTests
{
    private const string Seeded = "zqx-semeado-5731";
    private const string Entries = "SELECT count(*)::text FROM content.glossary_entry";
    private const string Decisions = "SELECT count(*)::text FROM content.criterion_decision";
    private const string Said = "Parece ter nome de pessoa. Reescreva, ou confirme que não é.";

    private const string Confirmations =
        "SELECT coalesce(string_agg(concat_ws('|', item_kind, item_id, actor_person_id, coalesce(reference, '-')), ','), '') FROM public.custody_event WHERE step = 'free_text_confirmed'";

    private const string Chain = "SELECT coalesce(string_agg(event::text, ' '), '') FROM public.custody_event AS event";

    [DatabaseFact]
    public async Task EntryWithAPersonNameIsRefusedNamingTheFieldAndTheKind()
    {
        await using var world = await ReversalScreensWorld.StartAsync(recognizer: FindingTheSeeded());

        var refused = await world.PostAsync(ScreenPaths.Glossary, Entry(Seeded));

        Assert.Equal((HttpStatusCode.OK, null), (refused.Status, refused.Location));
        Assert.Contains(ErrorUnder(GlossaryEntryScreen.ContextField), refused.Page, StringComparison.Ordinal);
        Assert.Single(refused.Page.Split("class=\"field__error\"")[1..]);
        Assert.Equal("0", await world.ScalarAsync(Entries));
    }

    [DatabaseFact]
    public async Task CriterionWithAPersonNameIsRefused()
    {
        await using var world = await ReversalScreensWorld.StartAsync(recognizer: FindingTheSeeded());

        var refused = await world.PostAsync(ScreenPaths.Criteria, Criterion(Seeded));

        Assert.Equal((HttpStatusCode.OK, null), (refused.Status, refused.Location));
        Assert.Contains(ErrorUnder(CriterionScreen.DecisionField), refused.Page, StringComparison.Ordinal);
        Assert.Single(refused.Page.Split("class=\"field__error\"")[1..]);
        Assert.Equal("0", await world.ScalarAsync(Decisions));
    }

    [DatabaseTheory]
    [InlineData(true, Entries)]
    [InlineData(false, Decisions)]
    public async Task ConfirmationIsRecordedWithoutTheText(bool entry, string count)
    {
        await using var world = await ReversalScreensWorld.StartAsync(recognizer: FindingTheSeeded());
        var (address, typed) = Form(entry, Seeded);
        var refused = await world.PostAsync(address, typed);

        var recorded = await world.PostAsync(address, Confirming(typed, refused));

        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Equal("1", await world.ScalarAsync(count));
        Assert.Equal($"domain|{SubmissionWorld.Domain}|{world.Curator}|-", await world.ScalarAsync(Confirmations));
        Assert.DoesNotContain(Seeded, await world.ScalarAsync(Chain), StringComparison.OrdinalIgnoreCase);
    }

    [DatabaseTheory]
    [InlineData(true, Entries)]
    [InlineData(false, Decisions)]
    public async Task ConfirmationOfAnotherTextDoesNotCount(bool entry, string count)
    {
        await using var world = await ReversalScreensWorld.StartAsync(recognizer: FindingTheSeeded());
        var refused = await world.PostAsync(Form(entry, Seeded).Address, Form(entry, Seeded).Typed);
        var (address, changed) = Form(entry, $"{Seeded} zqx-outro");

        var again = await world.PostAsync(address, Confirming(changed, refused));

        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.Contains(Said, again.Page, StringComparison.Ordinal);
        Assert.Equal(("0", ""), (await world.ScalarAsync(count), await world.ScalarAsync(Confirmations)));
    }

    [DatabaseTheory]
    [InlineData(true, Entries)]
    [InlineData(false, Decisions)]
    public async Task StoppedServiceRecordsNothing(bool entry, string count)
    {
        await using var world = await ReversalScreensWorld.StartAsync(recognizer: new GroupTableRecognizer { Down = true });
        var (address, typed) = Form(entry, "zqx-livre");

        var refused = await world.PostAsync(address, typed);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("não foi possível conferir se o texto tem dado pessoal, e nada foi registrado", refused.Page, StringComparison.Ordinal);
        Assert.All(typed.Values, value => Assert.Contains(value, refused.Page, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync(count));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SeededValueIsInNoLogNorChain(bool entry)
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true, recognizer: FindingTheSeeded());
        var (address, typed) = Form(entry, Seeded);

        var refused = await world.PostAsync(address, typed);
        var recorded = await world.PostAsync(address, Confirming(typed, refused));

        Assert.Equal((null, HttpStatusCode.SeeOther), (refused.Location, recorded.Status));
        Assert.DoesNotContain(Seeded, recorded.Location, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains(Seeded, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(Seeded, await world.ScalarAsync(Chain), StringComparison.OrdinalIgnoreCase);
    }

    private static GroupTableRecognizer FindingTheSeeded() => new() { Words = { new(Seeded, OccurrenceKinds.Person, 0) } };

    private static string ErrorUnder(string field) => $"<p id=\"{field}-erro\" class=\"field__error\" role=\"alert\">{Said}</p>";

    private static (string Address, Dictionary<string, string> Typed) Form(bool entry, string text) =>
        entry ? (ScreenPaths.Glossary, Entry(text)) : (ScreenPaths.Criteria, Criterion(text));

    private static Dictionary<string, string> Entry(string context) => new(StringComparer.Ordinal)
    {
        [GlossaryEntryScreen.TermField] = "zqx-termo",
        [GlossaryEntryScreen.MeaningField] = "zqx-sentido",
        [GlossaryEntryScreen.ContextField] = context,
        [GlossaryEntryScreen.ExampleField] = "zqx-exemplo",
    };

    private static Dictionary<string, string> Criterion(string decision) => new(StringComparer.Ordinal)
    {
        [CriterionScreen.QuestionField] = "zqx-pergunta",
        [CriterionScreen.DecisionField] = decision,
        [CriterionScreen.ReasonField] = "zqx-razao",
    };

    // The box marked on the page shown, with the hidden mark that page carries.
    private static Dictionary<string, string> Confirming(Dictionary<string, string> typed, Reply shown) => new(typed, StringComparer.Ordinal)
    {
        [FreeTextFindings.ConfirmedField] = "true",
        [FreeTextFindings.ShownField] = ShownMark().Match(shown.Page).Groups["mark"].Value,
    };

    [GeneratedRegex("name=\"" + FreeTextFindings.ShownField + "\" value=\"(?<mark>[^\"]+)\"", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex ShownMark();
}
