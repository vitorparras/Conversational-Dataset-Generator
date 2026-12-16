using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Settings;

namespace Core.Host.Tests;

/// <summary>
/// How a form tells which fields are required (issue 867, CA-2): no label says "(obrigatório)"; a form whose fields are all required, with more than one, says "Todos os campos são obrigatórios."
/// once; a form that mixes required and optional fields marks only the optional ones; a form of one field says nothing; and a required field is still announced as required.
/// </summary>
public sealed class RequiredFieldsTests
{
    private const string Phrase = "Todos os campos são obrigatórios.";

    [Fact]
    public async Task ARequiredFieldSaysNothingInItsLabelAndIsStillAnnouncedAsRequired()
    {
        var page = await ScreenPattern.RenderAsync(typeof(Field), new Dictionary<string, object?> { ["Id"] = "zqx", ["Caption"] = "Zqx", ["Required"] = true });

        Assert.DoesNotContain("(obrigatório)", page, StringComparison.Ordinal);
        Assert.Contains("aria-required=\"true\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARequiredGroupOfChoicesSaysNothingInItsLegendAndIsStillAnnouncedAsRequired()
    {
        var page = await ScreenPattern.RenderAsync(typeof(ChoiceGroup), new Dictionary<string, object?>
        {
            ["Name"] = "zqx",
            ["Legend"] = "Zqx",
            ["Options"] = new[] { new ChoiceGroup.Option("a", "A"), new ChoiceGroup.Option("b", "B") },
            ["Required"] = true,
        });

        Assert.DoesNotContain("(obrigatório)", page, StringComparison.Ordinal);
        Assert.Contains("role=\"radiogroup\" aria-required=\"true\"", page, StringComparison.Ordinal);
    }

    public static TheoryData<Type, Dictionary<string, object?>> AllRequired => new()
    {
        { typeof(PasswordScreen), new() },
        { typeof(ConfigurationChangeScreen), new() { ["Keys"] = Array.Empty<Field.Option>(), ["Pending"] = Array.Empty<PendingChange>(), ["Actor"] = 1L } },
        { typeof(EmptyingConfirmScreen), new() { ["ItemId"] = 1L, ["Domain"] = "zqx" } },
        { typeof(FirstOperatorScreen), new() },
        {
            typeof(ReportRegion), new()
            {
                ["Shown"] = new MaterialText.View(1, null, [], 1),
                ["Report"] = new ReportRegion.Given([], null, ReportRegion.Standing.Asked),
                ["Pieces"] = new[] { new AnnotationSupport(1, 0, 0, 3, 1) },
                ["Texts"] = new Dictionary<long, ContentReadResult> { [1] = new() { Outcome = ContentReadOutcome.Read, Text = "zqx" } },
            }
        },
        { typeof(ReversalRequestScreen), new() { ["Draft"] = new ReversalRequestDraft(), ["Problems"] = new Dictionary<ReversalRequestField, ReversalRequestScreen.Problem>() } },
    };

    [Theory]
    [MemberData(nameof(AllRequired))]
    public async Task AFormWhoseFieldsAreAllRequiredSaysSoOnce(Type screen, IDictionary<string, object?> given)
    {
        var page = await ScreenPattern.RenderAsync(screen, given);

        Assert.Equal(1, Count(page, Phrase));
        var firstControl = new Regex("<(?:input(?![^>]*type=\"hidden\")|select|textarea|fieldset)[ >]", RegexOptions.None, TimeSpan.FromSeconds(1)).Match(page);
        Assert.True(firstControl.Success);
        Assert.InRange(page.IndexOf(Phrase, StringComparison.Ordinal), 0, firstControl.Index);
        Assert.DoesNotContain("(obrigatório)", page, StringComparison.Ordinal);
    }

    public static TheoryData<Type, Dictionary<string, object?>, int> Mixed => new()
    {
        { typeof(OperatorFormScreen), new(), 1 },
        { typeof(CriterionScreen), new() { ["Draft"] = new CriterionDraft(null, null, null), ["Refused"] = CriterionScreen.Problem.None, ["InForce"] = Array.Empty<CriterionDecision>() }, 1 },
        { typeof(GlossaryEntryScreen), new() { ["Draft"] = new GlossaryDraft(null, null, null, null), ["Refused"] = GlossaryEntryScreen.Problem.None, ["InForce"] = Array.Empty<GlossaryEntry>() }, 3 },
    };

    [Theory]
    [MemberData(nameof(Mixed))]
    public async Task AFormThatMixesRequiredAndOptionalFieldsMarksOnlyTheOptionalOnes(Type screen, IDictionary<string, object?> given, int optional)
    {
        var page = await ScreenPattern.RenderAsync(screen, given);

        Assert.DoesNotContain(Phrase, page, StringComparison.Ordinal);
        Assert.Equal(optional, Count(page, "(opcional)"));
        Assert.DoesNotContain("(obrigatório)", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// A form of one field, and the submission, whose only optional choice is the box that says the origin is unknown, the alternative its hint already tells: neither says the phrase.
    /// </summary>
    public static TheoryData<Type, Dictionary<string, object?>> NotAllRequired => new()
    {
        { typeof(SampleRejectScreen), new() { ["Batch"] = 1L, ["Position"] = 1, ["Action"] = "/zqx", ["Back"] = "/zqx" } },
        { typeof(SubmissionFields), new() { ["Action"] = "/zqx", ["Offer"] = new SubmissionFields.Choices([new ChoiceGroup.Option("zqx", "Zqx")], ["txt"], ["zqx"], 1) } },
    };

    [Theory]
    [MemberData(nameof(NotAllRequired))]
    public async Task AFormOfOneFieldOrWithAnOptionalBoxSaysNothingAboutIt(Type screen, IDictionary<string, object?> given)
    {
        var page = await ScreenPattern.RenderAsync(screen, given);

        Assert.DoesNotContain(Phrase, page, StringComparison.Ordinal);
        Assert.DoesNotContain("(obrigatório)", page, StringComparison.Ordinal);
    }

    private static int Count(string page, string text) => (page.Length - page.Replace(text, "", StringComparison.Ordinal).Length) / text.Length;
}
