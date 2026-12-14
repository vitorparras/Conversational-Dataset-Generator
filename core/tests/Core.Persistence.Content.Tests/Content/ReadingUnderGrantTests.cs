using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>A person reads a text only under the grant valid in the domain at that instant, and the event of the reading names that grant, whose row keeps the purpose.</summary>
[Trait("Category", "Database")]
public sealed class ReadingUnderGrantTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Events = "SELECT count(*) FROM public.custody_event";
    private const string References = "SELECT coalesce(string_agg(coalesce(reference, 'none'), ';' ORDER BY sequence), '') FROM public.custody_event";
    private const string GrantOf = "SELECT 'concessao/' || id FROM public.domain_grant WHERE person_id = @person AND domain_id = 1 AND revoked_at IS NULL";
    private const string Revoke = "UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = @person";

    /// <summary>Makes the grant of the person expired yesterday, which only the superuser can, setting aside for the one statement the trigger that lets a grant only be revoked.</summary>
    private const string Expire =
        "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; "
        + "UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' WHERE person_id = @person AND domain_id = 1; "
        + "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked";
    private const string PurposesRead =
        "SELECT string_agg(g.purpose, ';' ORDER BY e.sequence) FROM public.custody_event e JOIN public.domain_grant g ON e.reference = 'concessao/' || g.id";
    private const string TermsRead =
        "SELECT string_agg(g.term_reference, ';' ORDER BY e.sequence) FROM public.custody_event e JOIN public.domain_grant g ON e.reference = 'concessao/' || g.id";
    private const string ImmutableSqlState = "CE001";

    [DatabaseFact]
    public async Task ReadWithoutAGrantInForceOpensNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        _ = await world.ScalarAsync(Revoke, ("person", reader));

        var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.RawText, 1, item), TestContext.Current.CancellationToken);

        Assert.Equal((ContentReadOutcome.WithoutGrant, null, 0L), (result.Outcome, result.Text, await world.ScalarAsync(Events)));
    }

    // Each column a person reads only under a grant is its own case: the one of the raw text above does not prove the others.
    [DatabaseFact]
    public async Task SanitizedPseudonymizedAndOccurrencesWithoutAGrantInForceOpenNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem(Raw, "sanitizado zqx", "pseudonimizado zqx"), TestContext.Current.CancellationToken);
        _ = await world.ScalarAsync(Revoke, ("person", reader));
        var before = await world.ScalarAsync(Events);
        var outcomes = new List<(ContentReadOutcome, string?)>();

        foreach (var column in new[] { ContentColumns.SanitizedText, ContentColumns.PseudonymizedText, ContentColumns.Occurrences })
        {
            var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), column, 1, item), TestContext.Current.CancellationToken);
            outcomes.Add((result.Outcome, result.Text));
        }

        Assert.Equal([(ContentReadOutcome.WithoutGrant, null), (ContentReadOutcome.WithoutGrant, null), (ContentReadOutcome.WithoutGrant, null)], outcomes);
        Assert.Equal(before, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ReadEventCarriesTheGrant()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);

        var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.RawText, 1, item), TestContext.Current.CancellationToken);

        Assert.Equal((ContentReadOutcome.Read, await world.ScalarAsync(GrantOf, ("person", reader))), (result.Outcome, await world.ScalarAsync(References)));
    }

    [DatabaseFact]
    public async Task ReadEventWithAnotherPersonsGrantIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        var othersGrant = long.Parse(((string)(await world.ScalarAsync(GrantOf, ("person", curator)))!)["concessao/".Length..], System.Globalization.CultureInfo.InvariantCulture);
        var reading = CustodyEvent.Of(CustodyAuthor.Person(reader), new CustodyItem(CustodyItemKind.ItemText, item), CustodyStep.RawTextRead, CustodyReason.ContentRead);

        var recorded = await new CustodyChain(world.DataSource).AppendAsync(reading.UnderGrant(othersGrant), TestContext.Current.CancellationToken);

        Assert.Equal((CustodyOutcome.WithoutGrant, 0L), (recorded.Outcome, await world.ScalarAsync(Events)));
    }

    [DatabaseTheory]
    [InlineData(Revoke)]
    [InlineData(Expire)]
    public async Task ReadEventWithItsOwnGrantOutOfForceIsRefused(string outOfForce)
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        var ownGrant = long.Parse(((string)(await world.ScalarAsync(GrantOf, ("person", reader)))!)["concessao/".Length..], System.Globalization.CultureInfo.InvariantCulture);
        _ = await world.AsSuperuserAsync(outOfForce, ("person", reader));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.domain_grant WHERE id = @id AND revoked_at IS NULL AND expires_at > now()", ("id", ownGrant)));
        var reading = CustodyEvent.Of(CustodyAuthor.Person(reader), new CustodyItem(CustodyItemKind.ItemText, item), CustodyStep.RawTextRead, CustodyReason.ContentRead);

        var recorded = await new CustodyChain(world.DataSource).AppendAsync(reading.UnderGrant(ownGrant), TestContext.Current.CancellationToken);

        Assert.Equal((CustodyOutcome.WithoutGrant, 0L), (recorded.Outcome, await world.ScalarAsync(Events)));
    }

    [DatabaseFact]
    public async Task PurposeOfAReadIsTheOneOfTheGrantInForceThen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        var request = new ContentRead(ContentActor.Person(reader), ContentColumns.RawText, 1, item);
        _ = await world.Reader.ReadAsync(request, TestContext.Current.CancellationToken);
        _ = await world.ScalarAsync(Revoke, ("person", reader));
        _ = await world.ScalarAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + "VALUES (@person, 1, now() + interval '30 days', 'zqx-finalidade: a renovada', 'zqx-termo/2', 'Anotação')",
            ("person", reader));

        _ = await world.Reader.ReadAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("zqx-finalidade: os testes;zqx-finalidade: a renovada", await world.ScalarAsync(PurposesRead));
    }

    // The term the reading answers is the one of the grant its own event names, also when the grant changed between two readings.
    [DatabaseFact]
    public async Task TermOfAReadIsTheOneOfTheGrantItsEventNames()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        var request = new ContentRead(ContentActor.Person(reader), ContentColumns.RawText, 1, item);
        var first = await world.Reader.ReadAsync(request, TestContext.Current.CancellationToken);
        _ = await world.ScalarAsync(Revoke, ("person", reader));
        _ = await world.ScalarAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + "VALUES (@person, 1, now() + interval '30 days', 'zqx-finalidade: a renovada', 'zqx-termo/2', 'Anotação')",
            ("person", reader));

        var second = await world.Reader.ReadAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("zqx-termo/2", second.Term);
        Assert.Equal(await world.ScalarAsync(TermsRead), $"{first.Term};{second.Term}");
    }

    [DatabaseFact]
    public async Task SystemReadNeedsNoGrant()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        _ = await world.ScalarAsync("UPDATE public.domain_grant SET revoked_at = now()");

        var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), TestContext.Current.CancellationToken);

        Assert.Equal((ContentReadOutcome.Read, Raw, "none", (string?)null), (result.Outcome, result.Text, await world.ScalarAsync(References), result.Term));
    }

    [DatabaseFact]
    public async Task ReadEventCannotBeChangedNorRemoved()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.RawText, 1, item), TestContext.Current.CancellationToken);
        var recorded = await world.ScalarAsync(References);

        var changed = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE public.custody_event SET reference = NULL"));
        var removed = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("DELETE FROM public.custody_event"));

        Assert.Equal((ImmutableSqlState, ImmutableSqlState, recorded), (changed.SqlState, removed.SqlState, await world.ScalarAsync(References)));
    }
}
