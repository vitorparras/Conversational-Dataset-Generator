using Core.Persistence.Content;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// Annotations recorded together by several people, each of an item of their own: each writes an event of the chain, which gives a link to one of them at a time, and all are recorded. So are the
/// drafts of them, which the database lets through one at a time.
/// </summary>
[Trait("Category", "Database")]
public sealed class SimultaneousAnnotationTests
{
    /// <summary>
    /// The four writings meet after each read what the others are about to change, and so do the ones that lost, until one is left: each arrival waits for all of its round. The sequence counts the
    /// arrivals whatever is rolled back: four, three more, two more and the last.
    /// </summary>
    private const string MeetingOfTheFour =
        "CREATE SEQUENCE public.zqx_arrived; GRANT SELECT ON SEQUENCE public.zqx_arrived TO PUBLIC; "
        + "CREATE FUNCTION public.zqx_meet() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "DECLARE deadline timestamptz := clock_timestamp() + interval '20 seconds'; arrival bigint := nextval('public.zqx_arrived'); "
        + "awaited bigint := CASE WHEN arrival <= 4 THEN 4 WHEN arrival <= 7 THEN 7 WHEN arrival <= 9 THEN 9 ELSE arrival END; "
        + "BEGIN WHILE (SELECT last_value FROM public.zqx_arrived) < awaited LOOP "
        + "IF clock_timestamp() > deadline THEN RAISE EXCEPTION 'the annotations never met'; END IF; PERFORM pg_sleep(0.005); END LOOP; RETURN NEW; END $f$; ";

    private const string AtTheChain =
        "CREATE TRIGGER zqx_meet BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'annotation_recorded') EXECUTE FUNCTION public.zqx_meet()";

    private const string AtTheDrafts = "CREATE TRIGGER zqx_meet BEFORE INSERT ON content.annotation_draft FOR EACH ROW EXECUTE FUNCTION public.zqx_meet()";

    private const string Arrivals = "SELECT last_value::text FROM public.zqx_arrived";

    private const string Events =
        "SELECT concat_ws('|', actor_person_id, count(*)) FROM public.custody_event WHERE step = 'annotation_recorded' GROUP BY actor_person_id ORDER BY actor_person_id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task FourPeopleWhoAnnotateAtOnceAreAllRecordedWithAnEventEach()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var given = await GivenToFourAsync(world);
        var rows = new List<AnnotationRow>();
        foreach (var (person, item) in given)
        {
            rows.Add(await SeededAnnotations.InOpenCampaignAsync(world.Content.DataSource, SeededAnnotations.Row(1, person, item)));
        }

        await world.Content.Database.ExecuteAsSuperuserAsync(MeetingOfTheFour + AtTheChain);
        var annotations = new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);

        var results = await Task.WhenAll(rows.Select(row => Task.Run(() => annotations.RecordAsync(row, Token), Token)));

        Assert.Equal(Enumerable.Repeat(AnnotationOutcome.Recorded, given.Count), results.Select(result => result.Outcome));
        Assert.Equal(given.Select(pair => pair.Person).Order().Select(person => $"{person}|1"), await world.Content.Database.FirstColumnAsOwnerAsync(Events));
        Assert.Equal("10", Assert.Single(await world.Content.Database.FirstColumnAsOwnerAsync(Arrivals)));
    }

    [DatabaseFact]
    public async Task FourPeopleWhoMarkAtOnceHaveTheirDraftsKept()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var given = await GivenToFourAsync(world);
        await world.Content.Database.ExecuteAsSuperuserAsync(MeetingOfTheFour + AtTheDrafts);
        var drafts = new AnnotationDrafts(world.Content.DataSource, AssignmentWorld.DraftLifetime);
        var draft = new AnnotationDraft { Categories = "zqx-cat-a", Principal = "zqx-cat-a" };

        var outcomes = await Task.WhenAll(given.Select(pair => Task.Run(() => drafts.KeepAsync(1, pair.Person, pair.Item, draft, Token), Token)));

        Assert.Equal(Enumerable.Repeat(DraftOutcome.Kept, given.Count), outcomes);
        Assert.Equal((long)given.Count, await world.Content.AsSuperuserInDomainAsync(1, "SELECT count(DISTINCT person_id) FROM content.annotation_draft"));
        Assert.Equal("10", Assert.Single(await world.Content.Database.FirstColumnAsOwnerAsync(Arrivals)));
    }

    /// <summary>Four people who annotate, each given an item of their own.</summary>
    private static async Task<List<(long Person, long Item)>> GivenToFourAsync(AssignmentWorld world)
    {
        await world.Content.Database.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-c', 'Anotação'), ('zqx-anotadora-d', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        var given = new List<(long Person, long Item)>();
        foreach (var person in new[] { world.First, world.Second, await world.Content.PersonAsync("zqx-anotadora-c"), await world.Content.PersonAsync("zqx-anotadora-d") })
        {
            var item = await world.ItemAsync();
            _ = await world.AssignAsync(item, person);
            given.Add((person, item));
        }

        return given;
    }
}
