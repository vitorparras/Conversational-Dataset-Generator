using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;

namespace Core.Host.Tests;

/// <summary>
/// The field the server refused takes the focus of the keyboard on the forms that set a password (issue #1149): the change of the own password and the registration of a person. Only that
/// field asks for the focus, it is the one marked invalid and it points at its message; with nothing refused, the first field has it.
/// </summary>
public sealed class RefusedFieldFocusTests
{
    private static readonly Regex Focusing = new(@"<(?:input|select|textarea) [^>]*\bautofocus\b[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1));

    [Theory]
    [InlineData(PasswordScreen.Problem.None, "senha-atual")]
    [InlineData(PasswordScreen.Problem.Refused, "senha-atual")]
    [InlineData(PasswordScreen.Problem.EmptyReplacement, "senha-nova")]
    [InlineData(PasswordScreen.Problem.WeakReplacement, "senha-nova")]
    [InlineData(PasswordScreen.Problem.Mismatch, "senha-repetida")]
    [InlineData(PasswordScreen.Problem.NotWritten, "senha-atual")]
    public async Task TheChangeOfThePasswordGivesTheFocusToTheFieldRefused(PasswordScreen.Problem shown, string field)
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?> { [nameof(PasswordScreen.Shown)] = shown });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWeakNewPasswordIsTheFieldInvalidWithItsMessageBoundToIt()
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?> { [nameof(PasswordScreen.Shown)] = PasswordScreen.Problem.WeakReplacement });

        var input = Assert.Single(Focusing.Matches(page)).Value;
        Assert.Contains("aria-invalid=\"true\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"senha-nova-erro\"", input, StringComparison.Ordinal);
        Assert.Matches(new Regex("id=\"senha-nova-erro\"[^>]*>[^<]*pelo menos 15 caracteres", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
    }

    [Theory]
    [InlineData(CriterionScreen.Problem.None, null, null, CriterionScreen.QuestionField)]
    [InlineData(CriterionScreen.Problem.Incomplete, null, null, CriterionScreen.QuestionField)]
    [InlineData(CriterionScreen.Problem.Incomplete, "zqx-pergunta", null, CriterionScreen.DecisionField)]
    [InlineData(CriterionScreen.Problem.Incomplete, "zqx-pergunta", "zqx-decisao", CriterionScreen.ReasonField)]
    [InlineData(CriterionScreen.Problem.NotInForce, "zqx-pergunta", "zqx-decisao", CriterionScreen.ReplacesField)]
    [InlineData(CriterionScreen.Problem.NotRecorded, "zqx-pergunta", "zqx-decisao", CriterionScreen.QuestionField)]
    [InlineData(CriterionScreen.Problem.NotCuration, "zqx-pergunta", "zqx-decisao", CriterionScreen.QuestionField)]
    public async Task TheDecisionOfCriterionGivesTheFocusToTheFieldRefused(CriterionScreen.Problem refused, string? question, string? decision, string field)
    {
        var page = await ScreenPattern.RenderAsync(typeof(CriterionScreen), new Dictionary<string, object?>
        {
            [nameof(CriterionScreen.Draft)] = new CriterionDraft(question, decision, null),
            [nameof(CriterionScreen.Refused)] = refused,
            [nameof(CriterionScreen.InForce)] = Array.Empty<CriterionDecision>(),
        });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GlossaryEntryScreen.Problem.None, null, null, GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.Problem.Incomplete, null, null, GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.Problem.Incomplete, "zqx-comum", null, GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.Problem.NotInForce, null, null, GlossaryEntryScreen.ReplacesField)]
    [InlineData(GlossaryEntryScreen.Problem.ExampleInTheMaterial, null, null, GlossaryEntryScreen.ExampleField)]
    [InlineData(GlossaryEntryScreen.Problem.MaterialNotOpened, null, null, GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.Problem.NotRecorded, null, null, GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.Problem.NotCuration, null, null, GlossaryEntryScreen.TermField)]
    public Task TheEntryGivesTheFocusToTheFieldRefused(GlossaryEntryScreen.Problem refused, string? common, string? distinction, string field) =>
        AssertEntryFocusAsync(refused, new GlossaryDraft(null, null, null, null) { CommonMeaning = common, Distinction = distinction }, field);

    [Theory]
    [InlineData(null, null, null, null, GlossaryEntryScreen.MeaningField)]
    [InlineData("zqx-sentido", null, "zqx-distincao", null, GlossaryEntryScreen.CommonField)]
    [InlineData("zqx-sentido", "zqx-comum", null, null, GlossaryEntryScreen.DistinctionField)]
    [InlineData("zqx-sentido", null, null, null, GlossaryEntryScreen.ContextField)]
    [InlineData("zqx-sentido", null, null, "zqx-contexto", GlossaryEntryScreen.ExampleField)]
    public Task TheIncompleteEntryGivesTheFocusToTheFirstFieldMissing(string? meaning, string? common, string? distinction, string? context, string field) =>
        AssertEntryFocusAsync(GlossaryEntryScreen.Problem.Incomplete, new GlossaryDraft("zqx-termo", meaning, context, null) { CommonMeaning = common, Distinction = distinction }, field);

    [Fact]
    public Task TheEntryWrittenFromADoubtGivesTheFocusToWhatFollowsItsTerm() => AssertEntryFocusAsync(
        GlossaryEntryScreen.Problem.None,
        new GlossaryDraft("zqx-termo", null, null, null),
        GlossaryEntryScreen.MeaningField,
        new DoubtList.View([new GlossaryDoubt("zqx-termo", [new GlossaryDoubtRecord(7, 3, DateTimeOffset.UnixEpoch)])], Asked: 7));

    private static async Task AssertEntryFocusAsync(GlossaryEntryScreen.Problem refused, GlossaryDraft draft, string field, DoubtList.View? doubts = null)
    {
        var page = await ScreenPattern.RenderAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = draft,
            [nameof(GlossaryEntryScreen.Refused)] = refused,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Doubts)] = doubts ?? new DoubtList.View([], Asked: null),
        });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "pessoa-nome")]
    [InlineData(OperatorFormScreen.NameField, "pessoa-nome")]
    [InlineData(OperatorFormScreen.FunctionField, "pessoa-funcao")]
    [InlineData(OperatorFormScreen.SecretField, "pessoa-senha")]
    [InlineData(AccountEmailScreen.EmailField, "pessoa-email")]
    public async Task TheRegistrationGivesTheFocusToTheFieldRefused(string? refused, string field)
    {
        var page = await ScreenPattern.RenderAsync(typeof(OperatorFormScreen), new Dictionary<string, object?>
        {
            [nameof(OperatorFormScreen.ErrorField)] = refused,
            [nameof(OperatorFormScreen.ErrorReason)] = refused is null ? null : "Recusado.",
        });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWeakInitialPasswordIsTheFieldInvalidWithItsMessageBoundToIt()
    {
        const string Weak = "A senha precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns.";
        var page = await ScreenPattern.RenderAsync(typeof(OperatorFormScreen), new Dictionary<string, object?>
        {
            [nameof(OperatorFormScreen.ErrorField)] = OperatorFormScreen.SecretField,
            [nameof(OperatorFormScreen.ErrorReason)] = Weak,
        });

        var input = Assert.Single(Focusing.Matches(page)).Value;
        Assert.Contains("id=\"pessoa-senha\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-invalid=\"true\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"pessoa-senha-erro\"", input, StringComparison.Ordinal);
        Assert.Matches(new Regex($"id=\"pessoa-senha-erro\"[^>]*>[^<]*{Regex.Escape(Weak)}", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
    }
}
