using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Boundary.Contracts;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Ingestion.Sanitizing;

namespace Core.Host.Endpoints;

/// <summary>
/// Looks for personal data in what the curation writes freely, with the recognition the material that enters goes through: the names the service finds, whatever their kind, in the text
/// as written or in its form of a sentence, and the closed forms of identifier. It says the field and the kind, never the words found, so that nothing of the text reaches a log, an
/// address or the chain.
/// </summary>
internal sealed class FreeTextCheck
{
    /// <summary>The signs that may close a text after its mark of end.</summary>
    private const string Closing = "\"'”’»)]";

    private readonly Func<IRecognizer> recognizer;
    private readonly Sanitizer identifiers;

    /// <summary>The check over the recognizer and the sanitizer.</summary>
    /// <param name="recognizer">The recognizer, asked for at each check, since the service may have started again since the last one.</param>
    /// <param name="identifiers">Finds the documents, the accounts, the telephones and the addresses, by their closed forms.</param>
    internal FreeTextCheck(Func<IRecognizer> recognizer, Sanitizer identifiers)
    {
        this.recognizer = recognizer;
        this.identifiers = identifiers;
    }

    /// <summary>What looks like personal data in the fields of the form; none when the service could not say, and then nothing may be recorded.</summary>
    /// <param name="form">The form as sent.</param>
    /// <param name="fields">The names of the fields of free text, in the order of the screen.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    internal async Task<FreeTextFindings.View?> OfAsync(IFormCollection form, IReadOnlyList<string> fields, CancellationToken cancellationToken)
    {
        List<(string Field, string Text)> written = [.. fields.Select(field => (Field: field, Text: form[field].ToString().Trim())).Where(text => text.Text.Length > 0)];

        // The model finds in a sentence names it misses in loose words. Both forms go in one request, the sentences after the texts, so that the service answers for both or for none.
        // A text that is a sentence already goes once.
        List<string> asked = [.. written.Select(text => text.Text)];
        List<int> sentenceAt = [];
        foreach (var (_, text) in written)
        {
            var sentence = SentenceOf(text);
            sentenceAt.Add(sentence == text ? sentenceAt.Count : asked.Count);
            if (sentence != text)
            {
                asked.Add(sentence);
            }
        }

        var outcome = await recognizer().RecognizeItemAsync(SubmissionAnalysis.RequestOf([.. asked.Select(text => new ItemText(text, Author: null))]), cancellationToken).ConfigureAwait(false);
        if (outcome.Response is not { } response)
        {
            return null;
        }

        List<FreeTextFindings.Finding> found =
            [.. written.Select((text, index) => new FreeTextFindings.Finding(text.Field, KindsIn(response, [index, sentenceAt[index]], text.Text))).Where(finding => finding.Kinds.Count > 0)];
        var shown = SealOf(written, found);
        return new FreeTextFindings.View(found, shown)
        {
            Confirmed = found.Count > 0 && form.ContainsKey(FreeTextFindings.ConfirmedField) && form[FreeTextFindings.ShownField] == shown,
        };
    }

    /// <summary>The text with a capital at the start and a mark of end; a mark right before the quotes or the brackets that close the text ends it.</summary>
    private static string SentenceOf(string text) =>
        $"{char.ToUpperInvariant(text[0])}{text[1..]}{(text.AsSpan().TrimEnd(Closing) is [.., var last] && last is '.' or '!' or '?' or '…' ? "" : ".")}";

    private IReadOnlyList<string> KindsIn(ItemAnalysisResponse response, int[] forms, string text) =>
        [.. Named(response, forms).Concat(Identified(text)).Distinct(StringComparer.Ordinal)];

    private static IEnumerable<string> Named(ItemAnalysisResponse response, int[] forms) =>
        response.Occurrences.Where(occurrence => forms.Contains(occurrence.TextIndex)).Select(occurrence => occurrence.Kind switch
        {
            var kind when kind == OccurrenceKinds.Person => "nome de pessoa",
            var kind when kind == OccurrenceKinds.Location => "nome de lugar",
            var kind when kind == OccurrenceKinds.Organization => "nome de organização",
            _ => "dado pessoal",
        });

    private IEnumerable<string> Identified(string text) =>
        identifiers.Sanitize(text, []).Sanitized!.Report.SelectMany(step => step.Edits)
            .Select(edit => edit.Marker == SanitizationMarker.Contact ? "telefone ou endereço eletrônico" : "número de identificação");

    // Each part goes with its length, so that no text moved from one field to the next gives the digest of another form.
    private static string SealOf(IEnumerable<(string Field, string Text)> written, IEnumerable<FreeTextFindings.Finding> found)
    {
        var parts = written.SelectMany(text => new[] { text.Field, text.Text }).Concat(found.SelectMany(finding => finding.Kinds.Prepend(finding.Field)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Concat(parts.Select(part => string.Create(CultureInfo.InvariantCulture, $"{part.Length}:{part}"))))));
    }
}
