using Core.Ingestion;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Npgsql;

namespace Core.Host.Submissions;

/// <summary>
/// The pseudonymization of the items of a submission (issue 102, F3): the group of each mention is its referent, linked to the author whose group it shares; the conversation is swapped
/// in one draw (<see cref="SubmissionDraws"/>), and the items are then written in groups, each with its pseudonymized text, its map and its markers.
/// A swap that fails is told by the batch, the step, the position of the item it failed at, when it is known, and the type of the failure, never by its message nor by the text.
/// </summary>
internal static class SubmissionSwapping
{
    /// <summary>The step of the swap that draws the markers of the conversation and holds them for the batch.</summary>
    internal const string DrawStep = "pseudonym_draw";

    /// <summary>The step of the swap that writes each pseudonymized item.</summary>
    internal const string WriteStep = "pseudonym_write";

    /// <summary>How many items are written in one transaction: enough to spare most of the trips to the database, few enough that the group holds the chain only briefly.</summary>
    internal const int GroupSize = 25;

    /// <summary>Swaps every sanitized text of the material, holds its markers for the batch and writes each unit as a pseudonymized item, in the order of the units; answers them with every text written, original and pseudonymized.</summary>
    /// <param name="writing">Holds the swap and the writer, and the log that says at which step and item the swap failed.</param>
    /// <param name="kept">The domain and the batch, open, what the reader gave and the form it was declared in.</param>
    /// <param name="cleaned">The destinations decided, the position of each unit in the material and what the sanitization left of each unit.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <exception cref="InvalidOperationException">
    /// Every draw met a marker another batch holds, a marker the batch held was taken from it, or an occurrence falls outside its text or names nothing a marker stands for.
    /// </exception>
    /// <exception cref="NpgsqlException">The database refused a marker held or an item written.</exception>
    internal static async Task<(List<(long Item, ReadUnit Unit)> Items, List<string> Texts)> WriteAsync(
        SwapWriting writing, SubmissionStoring.Kept kept, Cleaned cleaned, CancellationToken cancellationToken)
    {
        var intake = writing.Intake;
        var writer = intake.Writer!;
        var author = kept.Actor;
        var written = new List<(long Item, ReadUnit Unit)>();
        var texts = new List<string>();
        var (step, at) = (DrawStep, (int?)null);
        try
        {
            var swapped = await SubmissionDraws.SwappedAsync(
                intake.Swap, (RequestsOf(kept.Accepted, cleaned), kept.Accepted is Conversation), markers => writer.ReserveMarkersAsync(author, kept.DomainId, kept.BatchId, markers, cancellationToken))
                .ConfigureAwait(false);
            step = WriteStep;
            IEnumerable<((ReadUnit Unit, Accommodation? Declared, int Position) Read, SanitizedText Clean, Pseudonymized Drawn)> units =
                kept.Material.Units.Zip(Accommodating.Of(kept.Material, kept.Form), cleaned.Positions).Zip(cleaned.Texts, swapped);
            foreach (var group in units.Chunk(GroupSize))
            {
                var first = written.Count;
                List<NewItemText> items = [];
                foreach (var one in group)
                {
                    at = first + items.Count;
                    items.Add(TextOf(kept, cleaned, one));
                }

                var write = await writer.AddPseudonymizedItemsAsync(author, kept.DomainId, new(kept.BatchId, items) { At = index => at = first + index }, cancellationToken).ConfigureAwait(false);
                if (write.Taken.Count > 0)
                {
                    throw new InvalidOperationException("A marker the batch held was taken from it.");
                }

                written.AddRange(write.ItemIds.Zip(group, (item, one) => (item, one.Read.Unit)));
                texts.AddRange(group.SelectMany(one => new[] { one.Read.Unit.Text, one.Drawn.Text }));
            }
        }
        catch (Exception failure) when (failure is InvalidOperationException or ArgumentException or NpgsqlException)
        {
            writing.Failed(kept.BatchId, step, at, failure);
            // An occurrence the swap cannot place is a failure of the writing like any other: the batch is rejected, and the message, which may carry the text, stays in the cause.
            if (failure is ArgumentException)
            {
                throw new InvalidOperationException("The swap could not place an occurrence of the batch.", failure);
            }

            throw;
        }

        return (written, texts);
    }

    /// <summary>The texts of the item of a unit, with what it declares it lost and where it stands in the material.</summary>
    private static NewItemText TextOf(
        SubmissionStoring.Kept kept, Cleaned cleaned, ((ReadUnit Unit, Accommodation? Declared, int Position) Read, SanitizedText Clean, Pseudonymized Drawn) one)
    {
        var (unit, declared, position) = one.Read;
        var accommodation = declared is null ? null : new ItemAccommodation(declared.FormCode, declared.Codes);
        var structure = ItemStructures.Of(kept.Accepted, position, one.Drawn);
        return DecidedItemTexts.Swapped(cleaned.Decided, position, unit.Text, one.Clean, one.Drawn) with { Accommodation = accommodation, Structure = structure };
    }

    /// <summary>The request of each unit: its sanitized text, each mention with its referent, and the author of its message.</summary>
    private static List<SwapRequest> RequestsOf(Material material, Cleaned cleaned)
    {
        var authors = MaterialTexts.AuthorsOf(material);
        return [.. cleaned.Positions.Zip(cleaned.Texts, (position, clean) => new SwapRequest
        {
            Sanitized = clean.Text,
            Occurrences = [.. clean.Pseudonyms.Select(occurrence => MentionReferents.Refer(occurrence, cleaned.Decided.AuthorGroups))],
            Author = authors[position],
        })];
    }

    /// <summary>What the analysis and the sanitization left of the material, by unit.</summary>
    /// <param name="Decided">The destination and the group of every occurrence of every text, and the group of each author.</param>
    /// <param name="Positions">The position in the material of the text of each unit.</param>
    /// <param name="Texts">The sanitized text of each unit, in the order of the units.</param>
    internal sealed record Cleaned(DecidedMaterial Decided, IReadOnlyList<int> Positions, IReadOnlyList<SanitizedText> Texts);
}
