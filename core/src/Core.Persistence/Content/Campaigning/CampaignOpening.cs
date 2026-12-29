using System.Security.Cryptography;
using System.Text.Json;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Campaigning;

/// <summary>
/// The opening of a campaign in the transaction of the caller: what the domain has for it, and then the campaign, its people under their codes, its items and who annotates what, drawn from the seed
/// kept with it.
/// </summary>
/// <param name="Scope">The transaction of the caller.</param>
/// <param name="Drawing">The arithmetic of the draw.</param>
/// <param name="Act">Who opens it, and where.</param>
/// <param name="Setting">What the running system has in force in the domain.</param>
internal sealed record CampaignOpening(CustodyScope Scope, CampaignDrawing Drawing, CampaignAct Act, CampaignSetting Setting)
{
    private const NpgsqlDbType TextArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text);
    private const int SeedSize = 32;

    /// <summary>The letters and digits of a code, without the ones read as another.</summary>
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>What the domain has now for what was declared, or for nothing yet.</summary>
    internal async Task<CampaignGround> GroundAsync(CampaignDeclaration? declared, CancellationToken cancellationToken)
    {
        var annotators = await RowsAsync(
            Scope,
            ContentQueries.ReadAnnotators,
            [Domain, new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)],
            row => new CampaignPerson(row.GetInt64(0), row.GetString(1)),
            cancellationToken).ConfigureAwait(false);
        var people = PeopleOf(declared);
        var readers = await ReadersAsync(declared?.Form, people, cancellationToken).ConfigureAwait(false);
        var pairable = Drawing.Pairable(people.Length, readers);
        var open = await ScalarAsync(Scope, (ContentQueries.ReadOpenCampaign, []), cancellationToken).ConfigureAwait(false);
        return new CampaignGround(Setting, annotators, readers.Count, open is not null)
        {
            ItemsDigest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(readers.Keys.Order()))),
            Readers = readers,
            Pairable = pairable,
            LargestShare = Drawing.LargestShare(pairable, readers.Count),
        };
    }

    /// <summary>Writes the campaign, and gives its identifier with the answer of the chain that refused an assignment, or none.</summary>
    internal async Task<(long Campaign, CustodyResult? Refused)> WriteAsync(CampaignDeclaration declared, CampaignGround ground, CancellationToken cancellationToken)
    {
        var seed = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(SeedSize));
        Bound[] values = [.. Values(declared, ground), new("seed", NpgsqlDbType.Text, seed)];
        var campaign = (long)(await ScalarAsync(Scope, (ContentQueries.InsertCampaign, values), cancellationToken).ConfigureAwait(false))!;
        Bound[] of = [Domain, new("campaign", NpgsqlDbType.Bigint, campaign)];
        var codes = CodesOf(PeopleOf(declared));
        Bound[] people = [new("people", AssignmentWriting.IdentifierArray, codes.Keys.ToArray()), new("labels", TextArray, codes.Values.ToArray())];
        _ = await ScalarAsync(Scope, (ContentQueries.InsertCampaignPeople, [.. of, .. people]), cancellationToken).ConfigureAwait(false);
        Bound items = new("items", AssignmentWriting.IdentifierArray, ground.Readers.Keys.ToArray());
        _ = await ScalarAsync(Scope, (ContentQueries.InsertCampaignItems, [.. of, items]), cancellationToken).ConfigureAwait(false);
        var replicated = (await RowsAsync(Scope, ContentQueries.ReadReplicatedItems, [items], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false)).ToHashSet();
        var names = await AssignmentWriting.DrawnNamesAsync(Scope, of, cancellationToken).ConfigureAwait(false);
        foreach (var (person, share) in Drawing.Split(seed, codes, ground.Readers, declared.PairPercent ?? 0, names).Where(drawn => drawn.Value.Count > 0))
        {
            var candidates = share.Select(item => new ReturnCandidate(item, ground.Readers[item].Contains(person), replicated.Contains(item)));
            var returning = Drawing.Returning(seed, codes[person], [.. candidates], declared.RepeatPercent ?? 0, names);
            var assignment = new AssignmentAct(CustodyAuthor.Person(Act.PersonId), new CustodyItem(CustodyItemKind.Campaign, campaign), Act.DomainId, person);
            if (await AssignmentWriting.MakeAsync(Scope, assignment, (campaign, seed, returning), share, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return (campaign, refused);
            }
        }

        return (campaign, null);
    }

    /// <summary>Every item the campaign would take, with who of its people read it before.</summary>
    private async Task<Dictionary<long, IReadOnlySet<long>>> ReadersAsync(string? form, long[] people, CancellationToken cancellationToken)
    {
        var items = await RowsAsync(Scope, ContentQueries.ReadItemsToAnnotate, [FormOf(form)], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);

        // The system reads who annotated what, since an annotation of another is hidden from a person.
        await ContentTransaction.DeclareInScopeAsync(Scope, ContentActor.Of(SystemWork.Assignment), Act.DomainId, cancellationToken).ConfigureAwait(false);
        Bound[] asked = [new("items", AssignmentWriting.IdentifierArray, items.ToArray()), new("people", AssignmentWriting.IdentifierArray, people)];
        var read = (await RowsAsync(Scope, ContentQueries.ReadItemReaders, asked, row => (Item: row.GetInt64(0), Person: row.GetInt64(1)), cancellationToken).ConfigureAwait(false))
            .ToLookup(row => row.Item, row => row.Person);
        await ContentTransaction.DeclareInScopeAsync(Scope, ContentActor.Person(Act.PersonId), Act.DomainId, cancellationToken).ConfigureAwait(false);
        return items.ToDictionary(item => item, IReadOnlySet<long> (item) => read[item].ToHashSet());
    }

    private static Dictionary<long, string> CodesOf(long[] people)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        while (codes.Count != people.Length)
        {
            _ = codes.Add($"{RandomNumberGenerator.GetString(CodeAlphabet, 3)}-{RandomNumberGenerator.GetString(CodeAlphabet, 3)}");
        }

        return people.Zip(codes).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    private static long[] PeopleOf(CampaignDeclaration? declared) => declared is null ? [] : [.. declared.People.Distinct()];

    private Bound[] Values(CampaignDeclaration declared, CampaignGround ground) =>
    [
        Domain, new("version", NpgsqlDbType.Text, ground.Setting.TaxonomyVersion), FormOf(declared.Form), new("pair", NpgsqlDbType.Integer, declared.PairPercent),
        new("repeat", NpgsqlDbType.Integer, declared.RepeatPercent), new("days", NpgsqlDbType.Integer, declared.RepeatDays ?? 0),
        new("categories", NpgsqlDbType.Boolean, declared.CountsCategories), new("principal", NpgsqlDbType.Boolean, declared.CountsPrincipal),
        new("axes", NpgsqlDbType.Boolean, declared.CountsAxes), new("suggestion", NpgsqlDbType.Boolean, declared.Suggestion),
        new("until", NpgsqlDbType.Date, declared.Stop is CampaignStop.OnDate ? declared.StopOn : null), new("floor", NpgsqlDbType.Integer, declared.FloorPercent),
        new("pairable", NpgsqlDbType.Integer, ground.Pairable), new("person", NpgsqlDbType.Bigint, Act.PersonId)
    ];

    private Bound Domain => new("domain", NpgsqlDbType.Integer, Act.DomainId);

    private static Bound FormOf(string? form) => new("form", NpgsqlDbType.Text, form);
}
