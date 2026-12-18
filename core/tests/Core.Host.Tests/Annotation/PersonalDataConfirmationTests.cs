using Core.Host.Screens;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;

namespace Core.Host.Tests.Annotation;

/// <summary>The refusal of a text that looks like personal data, rendered as the server renders it in each of the two forms: the error under each field, one box under the last of them, and the notice of the service stopped.</summary>
public sealed class PersonalDataConfirmationTests
{
    private const string Mark = "zqx-marca";

    [Theory]
    [InlineData(typeof(CriterionScreen), CriterionScreen.DecisionField, CriterionScreen.ReasonField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.MeaningField, GlossaryEntryScreen.ExampleField)]
    public async Task EachFieldFoundSaysItsKindAndOneBoxStandsUnderTheLast(Type screen, string first, string last)
    {
        var page = await ScreenPattern.DocumentAsync(screen, Refused(screen, new([new(first, ["nome de pessoa"]), new(last, ["nome de lugar"])], Mark)));

        Assert.Equal("Parece ter nome de pessoa. Reescreva, ou confirme que não é.", page.QuerySelector($"#{first}-erro")?.TextContent);
        Assert.Equal("Parece ter nome de lugar. Reescreva, ou confirme que não é.", page.QuerySelector($"#{last}-erro")?.TextContent);
        Assert.Equal(first, Assert.Single(page.QuerySelectorAll("[autofocus]")).Id);
        var box = Assert.Single(page.QuerySelectorAll($"input[type='checkbox'][name='{PersonalDataConfirmation.ConfirmedField}']"));
        Assert.False(box.HasAttribute("checked"));
        Assert.Contains($"{last}-erro", box.GetAttribute("aria-describedby"), StringComparison.Ordinal);
        Assert.Equal("Conferi: não é dado pessoal", box.ParentElement?.TextContent.Trim());
        Assert.Equal(Mark, Assert.Single(page.QuerySelectorAll($"input[name='{PersonalDataConfirmation.ShownField}']")).GetAttribute("value"));
    }

    [Theory]
    [InlineData(typeof(CriterionScreen), CriterionScreen.QuestionField)]
    [InlineData(typeof(CriterionScreen), CriterionScreen.DecisionField)]
    [InlineData(typeof(CriterionScreen), CriterionScreen.ReasonField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.TermField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.MeaningField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.CommonField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.DistinctionField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.ContextField)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.ExampleField)]
    public async Task EveryFieldOfFreeTextTakesTheErrorTheFocusAndTheBox(Type screen, string field)
    {
        var page = await ScreenPattern.DocumentAsync(screen, Refused(screen, new([new(field, ["nome de pessoa"])], Mark)));

        Assert.Equal("true", page.QuerySelector($"#{field}")?.GetAttribute("aria-invalid"));
        Assert.Equal(field, Assert.Single(page.QuerySelectorAll("[autofocus]")).Id);
        Assert.Single(page.QuerySelectorAll($"#{PersonalDataConfirmation.ConfirmedField}"));
    }

    [Fact]
    public async Task EveryFieldWrittenFreelyInTheFormIsChecked()
    {
        Assert.Equal(await WrittenFreelyInAsync(typeof(CriterionScreen)), CriterionScreen.Texts);
        Assert.Equal(await WrittenFreelyInAsync(typeof(GlossaryEntryScreen)), GlossaryEntryScreen.Texts);
    }

    // The form came back because the key could not be read: a box with no word of what it is about would ask for a blind confirmation.
    [Theory]
    [InlineData(typeof(CriterionScreen), CriterionScreen.ReasonField, CriterionScreen.Problem.NotRecorded)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.ExampleField, GlossaryEntryScreen.Problem.NotRecorded)]
    public async Task BoxIsNotShownWhenTheFieldDoesNotSayWhatWasFound(Type screen, string field, object problem)
    {
        var parameters = Refused(screen, new([new(field, ["nome de pessoa"])], Mark));
        parameters[nameof(CriterionScreen.Refused)] = problem;

        var page = await ScreenPattern.DocumentAsync(screen, parameters);

        Assert.Empty(page.QuerySelectorAll(".field__error"));
        Assert.Empty(page.QuerySelectorAll($"[name='{PersonalDataConfirmation.ConfirmedField}'], [name='{PersonalDataConfirmation.ShownField}']"));
    }

    [Theory]
    [InlineData(typeof(CriterionScreen))]
    [InlineData(typeof(GlossaryEntryScreen))]
    public async Task StoppedServiceIsSaidWithNoBoxToConfirm(Type screen)
    {
        var page = await ScreenPattern.DocumentAsync(screen, Refused(screen, PersonalDataConfirmation.View.Clean, checkedText: false));

        Assert.Contains("não foi possível conferir se o texto tem dado pessoal, e nada foi registrado", page.QuerySelector("[role='alert']")?.TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll($"#{PersonalDataConfirmation.ConfirmedField}"));
        Assert.Empty(page.QuerySelectorAll(".field__error"));
    }

    // Refused for another reason after the confirmation: the same text goes again without being confirmed twice.
    [Theory]
    [InlineData(typeof(CriterionScreen), CriterionScreen.DecisionField, CriterionScreen.Problem.NotRecorded)]
    [InlineData(typeof(GlossaryEntryScreen), GlossaryEntryScreen.MeaningField, GlossaryEntryScreen.Problem.NotRecorded)]
    public async Task ConfirmationGivenStaysMarkedWhenTheFormComesBackForAnotherReason(Type screen, string field, object problem)
    {
        var parameters = Refused(screen, new([new(field, ["nome de pessoa"])], Mark) { Confirmed = true });
        parameters[nameof(CriterionScreen.Refused)] = problem;

        var page = await ScreenPattern.DocumentAsync(screen, parameters);

        Assert.True(Assert.Single(page.QuerySelectorAll($"#{PersonalDataConfirmation.ConfirmedField}")).HasAttribute("checked"));
        Assert.Empty(page.QuerySelectorAll(".field__error"));
    }

    private static async Task<IEnumerable<string?>> WrittenFreelyInAsync(Type screen)
    {
        var page = await ScreenPattern.DocumentAsync(screen, Refused(screen, PersonalDataConfirmation.View.Clean, checkedText: false));
        return page.QuerySelectorAll("form textarea, form input[type='text']").Select(field => field.GetAttribute("name"));
    }

    private static Dictionary<string, object?> Refused(Type screen, PersonalDataConfirmation.View found, bool checkedText = true) => screen == typeof(CriterionScreen)
        ? new(StringComparer.Ordinal)
        {
            [nameof(CriterionScreen.Draft)] = new CriterionDraft("zqx-pergunta", "zqx-decisao", "zqx-razao"),
            [nameof(CriterionScreen.Refused)] = checkedText ? CriterionScreen.Problem.PersonalData : CriterionScreen.Problem.NotChecked,
            [nameof(CriterionScreen.InForce)] = Array.Empty<CriterionDecision>(),
            [nameof(CriterionScreen.Check)] = found,
        }
        : new(StringComparer.Ordinal)
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo"),
            [nameof(GlossaryEntryScreen.Refused)] = checkedText ? GlossaryEntryScreen.Problem.PersonalData : GlossaryEntryScreen.Problem.NotChecked,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Doubts)] = new DoubtList.View([], Asked: null),
            [nameof(GlossaryEntryScreen.Check)] = found,
        };
}
