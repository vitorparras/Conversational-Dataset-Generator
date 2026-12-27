using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Tests.Privacy;
using Core.Host.Tests.Submissions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// How many synthetic texts the check stops, by kind of text, over the answers of the model kept in core/tests/fixtures/free-text. The tests of the language service hold those answers
/// against the installed model, so that no service runs here.
/// </summary>
public sealed class FreeTextCheckMeasureTests
{
    private const string Field = "zqx-campo";

    private static readonly Lazy<IReadOnlyList<MeasuredText>> Measured = new(Read);

    [Theory]
    [InlineData("acronym", 7, 12)]
    [InlineData("slang", 7, 12)]
    [InlineData("code", 5, 12)]
    [InlineData("capitalized name", 18, 24)]
    [InlineData("lowercase name", 18, 24)]
    public async Task CheckStopsTheMeasuredCountOfEachKindOfText(string kind, int stopped, int total)
    {
        var stops = await Task.WhenAll(Measured.Value.Where(text => text.Kind == kind).Select(StopsAsync));

        Assert.Equal((stopped, total), (stops.Count(stop => stop), stops.Length));
    }

    [Theory]
    [InlineData("zqx nav 7", true)]
    [InlineData("texto zqx nav", false)]
    public async Task CodeIsStoppedAndNameInLowercasePasses(string written, bool stopped)
    {
        var text = Assert.Single(Measured.Value, text => text.Text == written);

        Assert.Equal(stopped, await StopsAsync(text));
    }

    private static async Task<bool> StopsAsync(MeasuredText text)
    {
        var recognizer = new GroupTableRecognizer();
        recognizer.Words.AddRange(text.Found.Select(kind => new GroupTableRecognizer.Word(text.Text, kind, 0)));
        var form = new FormCollection(new Dictionary<string, StringValues>(StringComparer.Ordinal) { [Field] = text.Text });

        var found = await new FreeTextCheck(() => recognizer, CompositionRoot.FormsOf()).OfAsync(form, [Field], TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        return !found.Allows;
    }

    private static IReadOnlyList<MeasuredText> Read()
    {
        var file = Path.Combine(RepositoryFiles.Root(), "core", "tests", "fixtures", "free-text", "measured-names.json");
        return JsonSerializer.Deserialize<MeasuredFile>(File.ReadAllText(file), JsonSerializerOptions.Web)?.Texts ?? throw new InvalidOperationException($"{file} has no texts.");
    }

    private sealed record MeasuredFile(IReadOnlyList<MeasuredText> Texts);

    private sealed record MeasuredText(string Kind, string Text, IReadOnlyList<string> Found);
}
