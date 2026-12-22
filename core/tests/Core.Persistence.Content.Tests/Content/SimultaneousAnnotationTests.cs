using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// Annotations recorded together by several people, each of an item of their own (issue 1515): each writes an event of the chain, which gives a link to one of them at a time, and all are recorded.
/// </summary>
[Trait("Category", "Database")]
public sealed class SimultaneousAnnotationTests
{
    /// <summary>
    /// The four events meet at the same tip of the chain, and so do the ones that lost it, until one is left: each arrival waits, after the tip was read, for all of its round. The sequence counts the
    /// arrivals whatever is rolled back: four, three more, two more and the last.
    /// </summary>
    private const string MeetingOfTheFour =
        "CREATE SEQUENCE public.zqx_arrived; GRANT SELECT ON SEQUENCE public.zqx_arrived TO PUBLIC; "
        + "CREATE FUNCTION public.zqx_meet() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "DECLARE deadline timestamptz := clock_timestamp() + interval '20 seconds'; arrival bigint := nextval('public.zqx_arrived'); "
        + "awaited bigint := CASE WHEN arrival <= 4 THEN 4 WHEN arrival <= 7 THEN 7 WHEN arrival <= 9 THEN 9 ELSE arrival END; "
        + "BEGIN WHILE (SELECT last_value FROM public.zqx_arrived) < awaited LOOP "
        + "IF clock_timestamp() > deadline THEN RAISE EXCEPTION 'the annotations never met'; END IF; PERFORM pg_sleep(0.005); END LOOP; RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_meet BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'annotation_recorded') EXECUTE FUNCTION public.zqx_meet()";

    private const string Events =
        "SELECT concat_ws('|', actor_person_id, count(*)) FROM public.custody_event WHERE step = 'annotation_recorded' GROUP BY actor_person_id ORDER BY actor_person_id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task FourPeopleWhoAnnotateAtOnceAreAllRecordedWithAnEventEach()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        await world.Content.Database.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-c', 'Anotação'), ('zqx-anotadora-d', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        long[] people = [world.First, world.Second, await world.Content.PersonAsync("zqx-anotadora-c"), await world.Content.PersonAsync("zqx-anotadora-d")];
        var rows = new List<AnnotationRow>();
        foreach (var person in people)
        {
            var item = await world.ItemAsync();
            _ = await world.AssignAsync(item, person);
            rows.Add(await SeededAnnotations.InOpenCampaignAsync(world.Content.DataSource, SeededAnnotations.Row(1, person, item)));
        }

        await world.Content.Database.ExecuteAsSuperuserAsync(MeetingOfTheFour);
        var annotations = new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);

        var results = await Task.WhenAll(rows.Select(row => Task.Run(() => annotations.RecordAsync(row, Token), Token)));

        Assert.Equal(Enumerable.Repeat(AnnotationOutcome.Recorded, people.Length), results.Select(result => result.Outcome));
        Assert.Equal(people.Order().Select(person => $"{person}|1"), await world.Content.Database.FirstColumnAsOwnerAsync(Events));
        Assert.Equal("10", Assert.Single(await world.Content.Database.FirstColumnAsOwnerAsync("SELECT last_value::text FROM public.zqx_arrived")));
    }
}
