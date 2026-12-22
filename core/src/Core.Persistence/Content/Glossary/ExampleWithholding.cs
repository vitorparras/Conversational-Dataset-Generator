using System.Security.Cryptography;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>
/// The work of the system that looks, in the texts of the material that came in, for the examples written before it: the ones of the glossary and the ones of the taxonomy in force. An example
/// found is withheld from then on, with an event in the chain that names the row and nothing of the example nor of the item. The material is not refused for it.
/// </summary>
public sealed class ExampleWithholding
{
    // Another writer of the chain is a passing conflict, and the whole writing is tried again after it.
    private static readonly RetryPlan Conflicts = RetryPlan.Fixed(3, TimeSpan.FromMilliseconds(200));

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>The withholding over the database, which opens the examples of the glossary through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Opens the examples with the key of their row.</param>
    public ExampleWithholding(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        (this.dataSource, this.protectedContent) = (dataSource, protectedContent);
    }

    /// <summary>Withholds every example of the domain that occurs, whole, in one of the texts, which must be committed already: an entry written meanwhile looks in them itself.</summary>
    /// <param name="domainId">The domain the material came into.</param>
    /// <param name="taxonomy">The examples of the taxonomy in force in the domain; none when it has no taxonomy.</param>
    /// <param name="texts">The original and the pseudonymized text of each item that came in, open.</param>
    /// <param name="cancellationToken">Cancels the withholding.</param>
    /// <exception cref="InvalidOperationException">An example could not be opened to be looked for, or the chain did not take the event; nothing was withheld.</exception>
    public async Task WithholdAsync(int domainId, TaxonomyExamples? taxonomy, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var material = texts.Select(ExampleCheck.Evened).ToList();
        var categories = (taxonomy?.Examples ?? []).Where(example => ExampleCheck.OccursIn(material, example.Text)).Select(example => example.Category).Distinct(StringComparer.Ordinal).ToList();
        var refused = await ConflictRetry.RunAsync(OnceAsync, refusal => refusal is not null && WriteRefusals.Conflicts(refusal), Conflicts, cancellationToken).ConfigureAwait(false);
        if (refused is not null)
        {
            throw WriteRefusals.Of(refused) ?? new InvalidOperationException("The examples that occur in the material could not be withheld.", refused);
        }

        async Task<PostgresException?> OnceAsync()
        {
            try
            {
                await WithholdingAsync(domainId, (taxonomy?.Version, categories), material, cancellationToken).ConfigureAwait(false);
                return null;
            }
            catch (PostgresException conflict) when (WriteRefusals.Conflicts(conflict) || WriteRefusals.Of(conflict) is not null)
            {
                return conflict;
            }
        }
    }

    private async Task WithholdingAsync(int domainId, (string? Version, List<string> Categories) taxonomy, List<string> material, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.GlossaryCheck), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            await ExampleTurn.TakeAsync(scope, domainId, cancellationToken).ConfigureAwait(false);
            var found = (await EntriesInAsync(scope, domainId, material, cancellationToken).ConfigureAwait(false)).Select(entry => ((long?)entry, (string?)null, (string?)null))
                .Concat(taxonomy.Categories.Select(category => ((long?)null, taxonomy.Version, (string?)category))).ToList();

            // Every row goes before the first event: who loads a version holds it and then asks for the chain, and the other order would lock both.
            var withheld = new List<long>();
            foreach (var one in found)
            {
                if (await InsertedAsync(scope, domainId, one, cancellationToken).ConfigureAwait(false) is { } row)
                {
                    withheld.Add(row);
                }
            }

            foreach (var row in withheld)
            {
                _ = await CustodyAppend.AppendOrRefuseAsync(scope, CustodyEvent.ExampleWithheld(domainId, row), cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<long?> InsertedAsync(CustodyScope scope, int domainId, (long? Entry, string? Version, string? Category) one, CancellationToken cancellationToken) =>
        await ScalarAsync(
            scope,
            (ContentQueries.InsertExampleWithheld,
            [
                new("domain", NpgsqlDbType.Integer, domainId), new("entry", NpgsqlDbType.Bigint, one.Entry), new("version", NpgsqlDbType.Text, one.Version),
                new("category", NpgsqlDbType.Text, one.Category),
            ]),
            cancellationToken).ConfigureAwait(false) as long?;

    // An example under a key declared lost is never shown again, so there is nothing of it to withhold; any other that does not open keeps the material from coming in unlooked.
    private async Task<List<long>> EntriesInAsync(CustodyScope scope, int domainId, List<string> material, CancellationToken cancellationToken)
    {
        var entries = await RowsAsync(
            scope,
            ContentQueries.ReadExamplesNotWithheld,
            [],
            row => (Id: row.GetInt64(0), Example: row.GetFieldValue<byte[]>(1), Key: new ContentKey(row.GetInt32(2), row.GetFieldValue<byte[]>(3))),
            cancellationToken).ConfigureAwait(false);
        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        try
        {
            return
            [
                .. entries.Where(entry => SealedValueRefusal.Of(lost, protectedContent, entry.Example, entry.Key)?.Outcome != ContentReadOutcome.KeyLossDeclared)
                    .Where(entry => ExampleCheck.OccursIn(material, protectedContent.Open(ContentColumns.GlossaryExample, domainId, entry.Example, entry.Key))).Select(entry => entry.Id)
            ];
        }
        catch (Exception refused) when (refused is EnvelopeRefusedException or CryptographicException)
        {
            throw new InvalidOperationException("An example of the glossary could not be opened to be looked for in the material.", refused);
        }
    }
}
