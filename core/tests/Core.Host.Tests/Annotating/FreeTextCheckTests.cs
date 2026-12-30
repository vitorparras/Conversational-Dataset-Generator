using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Analysis;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Annotating;

/// <summary>The check of personal data in the free text, with no route nor database: what it says of each field and kind, what a confirmation is worth, and what it answers with the service stopped.</summary>
public sealed class FreeTextCheckTests
{
    private const string First = "zqx-campo-a";
    private const string Second = "zqx-campo-b";
    private const string Seeded = "zqx-semeado";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("PERSON", "nome de pessoa")]
    [InlineData("LOCATION", "nome de lugar")]
    [InlineData("ORGANIZATION", "nome de organização")]
    [InlineData("ZQX", "dado pessoal")]
    public async Task NameFoundIsSaidByItsFieldAndItsKind(string kind, string said)
    {
        var found = await CheckedAsync(Finding(Seeded, kind), Typed("zqx-livre", $"zqx {Seeded}"));

        Assert.Null(found.SaidOf(First));
        Assert.Equal($"Parece ter {said}. Reescreva, ou confirme que não é.", found.SaidOf(Second));
        Assert.False(found.Allows);
    }

    [Theory]
    [InlineData("000.000.000-00", "número de identificação")]
    [InlineData("zqx@exemplo.invalid", "telefone ou endereço eletrônico")]
    [InlineData("000.000.000-00\num\fzqx 000.000.000-00\ndois\fzqx 000.000.000-00\ntrês", "número de identificação")]
    public async Task IdentifierIsFoundWithNoNameInTheText(string written, string said)
    {
        var found = await CheckedAsync(AnsweringRecognizer.Finding(), Typed($"zqx {written} zqx", "zqx-livre"));

        Assert.Equal($"Parece ter {said}. Reescreva, ou confirme que não é.", found.SaidOf(First));
        Assert.Null(found.SaidOf(Second));
    }

    // What another step of the sanitization changes is no personal data: letters read in the wrong encoding, and a line that opens every page.
    [Theory]
    [InlineData("zqx a\u00C3\u00A7\u00C3\u00A3o zqx")]
    [InlineData("zqx topo\num\fzqx topo\ndois\fzqx topo\ntr\u00EAs")]
    public async Task TextThatOnlyAnotherStepOfTheSanitizationChangesIsClean(string written)
    {
        Assert.NotEmpty(CompositionRoot.StepsOf().Steps.SelectMany(step => step.Edits(new(written, []))));

        var found = await CheckedAsync(AnsweringRecognizer.Finding(), Typed(written, "zqx-livre"));

        Assert.Empty(found.Found);
    }

    [Fact]
    public void OnlyTheStepOfTheIdentifiersRunsInTheCheck()
    {
        var checkedText = CompositionRoot.FormsOf().Sanitize("zqx-livre", []).Sanitized;

        Assert.Equal(new IdentifierStep(new TextBoundaries()).Name, Assert.Single(checkedText!.Report).Name);
    }

    [Fact]
    public async Task KindsOfOneFieldAreSaidOnceEach()
    {
        var recognizer = Finding(Seeded, OccurrenceKinds.Person);
        recognizer.Words.Add(new("zqx-lugar", OccurrenceKinds.Location, 1));

        var found = await CheckedAsync(recognizer, Typed($"{Seeded} zqx-lugar {Seeded}", ""));

        Assert.Equal("Parece ter nome de pessoa e nome de lugar. Reescreva, ou confirme que não é.", found.SaidOf(First));
    }

    [Fact]
    public async Task NameFoundOnlyInTheSentenceIsSaidOfTheFieldAsWritten()
    {
        const string Written = "zqx nav 000.000.000-00";
        var recognizer = Finding("Zqx nav", OccurrenceKinds.Person);

        var found = await CheckedAsync(recognizer, Typed("zqx-livre", Written));
        var confirmed = await CheckedAsync(recognizer, Typed("zqx-livre", Written, found.Shown));

        Assert.Null(found.SaidOf(First));
        Assert.Equal("Parece ter nome de pessoa e número de identificação. Reescreva, ou confirme que não é.", found.SaidOf(Second));
        Assert.Equal((false, true), (found.Allows, confirmed.Allows));
    }

    [Fact]
    public async Task NameFoundOnlyAsWrittenIsStillSaid()
    {
        var found = await CheckedAsync(Finding("zqx nav", OccurrenceKinds.Person), Typed("zqx nav", "zqx-livre"));

        Assert.Equal("Parece ter nome de pessoa. Reescreva, ou confirme que não é.", found.SaidOf(First));
        Assert.Null(found.SaidOf(Second));
    }

    [Fact]
    public async Task NameFoundOnlyInTheSentenceIsSaidOfItsFieldWithTheFieldBeforeItBlank()
    {
        var found = await CheckedAsync(Finding("Zqx nav", OccurrenceKinds.Person), Typed("", "zqx nav"));

        Assert.Equal("Parece ter nome de pessoa. Reescreva, ou confirme que não é.", found.SaidOf(Second));
    }

    // One request for both forms: a service that stops leaves no half of the answer to be read as a text with no name.
    [Theory]
    [InlineData("zqx livre", "Zqx livre.")]
    [InlineData("zqx livre?", "Zqx livre?")]
    [InlineData("é zqx!", "É zqx!")]
    [InlineData("z", "Z.")]
    [InlineData("zqx livre…", "Zqx livre…")]
    [InlineData("zqx livre...", "Zqx livre...")]
    [InlineData("zqx “livre.”", "Zqx “livre.”")]
    [InlineData("zqx \"livre!\"", "Zqx \"livre!\"")]
    [InlineData("zqx (livre?)", "Zqx (livre?)")]
    [InlineData("zqx 'livre.'", "Zqx 'livre.'")]
    [InlineData("zqx ‘livre.’", "Zqx ‘livre.’")]
    [InlineData("zqx «livre.»", "Zqx «livre.»")]
    [InlineData("zqx [livre.]", "Zqx [livre.]")]
    [InlineData("zqx (livre)", "Zqx (livre).")]
    [InlineData("zqx “livre”", "Zqx “livre”.")]
    [InlineData("zqx livre. zqx outra", "Zqx livre. zqx outra.")]
    [InlineData("ZQX LIVRE", "ZQX LIVRE.")]
    [InlineData("😂 zqx", "😂 zqx.")]
    [InlineData("zqx 😂", "Zqx 😂.")]
    public async Task EachTextIsAskedAsWrittenAndAsASentenceInOneRequest(string written, string sentence)
    {
        var recognizer = AnsweringRecognizer.Finding();

        _ = await CheckedAsync(recognizer, Typed(written, "zqx outro"));

        Assert.Equal([written, "zqx outro", sentence, "Zqx outro."], Assert.Single(recognizer.AskedItems).Texts.Select(text => text.Text));
    }

    [Fact]
    public async Task TextThatIsASentenceAlreadyIsAskedOnceAndEachNameIsSaidOfItsField()
    {
        var recognizer = AnsweringRecognizer.Finding();

        _ = await CheckedAsync(recognizer, Typed("Zqx livre.", "zqx nav"));
        var found = await CheckedAsync(Finding("Zqx nav", OccurrenceKinds.Person), Typed("Zqx livre.", "zqx nav"));

        Assert.Equal(["Zqx livre.", "zqx nav", "Zqx nav."], Assert.Single(recognizer.AskedItems).Texts.Select(text => text.Text));
        Assert.Null(found.SaidOf(First));
        Assert.Equal("Parece ter nome de pessoa. Reescreva, ou confirme que não é.", found.SaidOf(Second));
    }

    [Fact]
    public async Task CleanTextIsAllowedAndConfirmsNothingEvenWithTheBoxMarked()
    {
        var clean = await CheckedAsync(AnsweringRecognizer.Finding(), Typed("zqx-livre", ""));

        var marked = await CheckedAsync(AnsweringRecognizer.Finding(), Typed("zqx-livre", "", clean.Shown));

        Assert.Equal((true, false), (marked.Allows, marked.Confirmed));
    }

    [Fact]
    public async Task ConfirmationIsWorthForTheTextShown()
    {
        var shown = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, "zqx-livre"));

        var confirmed = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, "zqx-livre", shown.Shown));

        Assert.Equal((true, true), (confirmed.Allows, confirmed.Confirmed));
    }

    [Theory]
    [InlineData(Seeded + " zqx", "zqx-livre")]
    [InlineData(Seeded + ".", "zqx-livre")]
    [InlineData(Seeded, "zqx-livre-mudado")]
    [InlineData("zqx-livre", Seeded)]
    public async Task ConfirmationIsNotWorthForAnotherText(string first, string second)
    {
        var shown = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, "zqx-livre"));

        var again = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(first, second, shown.Shown));

        Assert.Equal((false, false), (again.Allows, again.Confirmed));
    }

    // The two forms give the same characters in a row: only the length of each part tells them apart.
    [Fact]
    public async Task ConfirmationIsNotWorthForTheSameWordsMovedFromOneFieldToTheOther()
    {
        var shown = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, "zqx-livre"));

        var again = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed($"{Seeded}{Second}zqx-livre", "", shown.Shown));

        Assert.False(again.Allows);
    }

    [Fact]
    public async Task ConfirmationIsNotWorthForAKindThatWasNotShown()
    {
        var shown = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Location), Typed(Seeded, ""));

        var again = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, "", shown.Shown));

        Assert.False(again.Allows);
    }

    [Fact]
    public async Task MarkOfTheTextWithTheBoxNotMarkedConfirmsNothing()
    {
        var shown = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), Typed(Seeded, ""));
        var form = Typed(Seeded, "", shown.Shown);
        _ = form.Remove(FreeTextFindings.ConfirmedField);

        var again = await CheckedAsync(Finding(Seeded, OccurrenceKinds.Person), form);

        Assert.False(again.Allows);
    }

    [Fact]
    public async Task StoppedServiceSaysNothingOfTheTextAndIsNotAskedAgain()
    {
        var recognizer = AnsweringRecognizer.Unavailable(UnavailabilityReason.ConnectionRefused);

        Assert.Null(await CheckWith(recognizer).OfAsync(new FormCollection(Typed("000.000.000-00", "")), [First, Second], Token));
        Assert.Single(recognizer.AskedItems);
    }

    private static GroupTableRecognizer Finding(string word, string kind) => new() { Words = { new(word, kind, 0) } };

    private static FreeTextCheck CheckWith(IRecognizer recognizer) => new(() => recognizer, CompositionRoot.FormsOf());

    private static async Task<FreeTextFindings.View> CheckedAsync(IRecognizer recognizer, Dictionary<string, StringValues> form)
    {
        var found = await CheckWith(recognizer).OfAsync(new FormCollection(form), [First, Second], Token);
        Assert.NotNull(found);
        return found;
    }

    private static Dictionary<string, StringValues> Typed(string first, string second) =>
        new(StringComparer.Ordinal) { [First] = first, [Second] = second };

    private static Dictionary<string, StringValues> Typed(string first, string second, string shown) =>
        new(Typed(first, second), StringComparer.Ordinal) { [FreeTextFindings.ConfirmedField] = "true", [FreeTextFindings.ShownField] = shown };
}
