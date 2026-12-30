using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Host.Submissions;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// A measurement, run by hand: how long a submission of five hundred items takes with the glossary empty and full, and how long an entry takes to be recorded, checked and sent again
/// over a domain of the size given, and how long a new entry and a new decision of criterion take to be recorded by who has as many in force as given. It prints one line per time and judges none. Over the code of production, a throwaway database and synthetic text, with connections pooled as in
/// production and without the time of the language service, which another process answers for.
/// Run: dotnet run --configuration Release --project core/tests/Core.Host.Tests -- --explicit only --filter-class "*GlossaryAndSubmissionMeasurementTests" --show-live-output on
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryAndSubmissionMeasurementTests(ITestOutputHelper output)
{
    private const int Times = 5;
    private const int Together = 500;
    private const int Curator = 2;
    private const string InTheLast = "zqx exemplo do ultimo item";

    /// <summary>Past it a case is not repeated: the line already says how long it takes.</summary>
    private static readonly TimeSpan Ceiling = TimeSpan.FromMinutes(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory(Explicit = true)]
    [InlineData(0)]
    [InlineData(500)]
    public Task SubmissionWithTheGlossaryEmptyAndFull(int entries)
    {
        AssertOptimized();
        return MeasureTheSubmissionAsync(entries, Together, Times);
    }

    [DatabaseTheory(Explicit = true)]
    [InlineData(1_000)]
    [InlineData(30_000)]
    public Task EntryOverADomainOfThisSize(int items)
    {
        AssertOptimized();
        return MeasureTheEntryAsync(items, Together, Times);
    }

    [DatabaseTheory(Explicit = true)]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(1_000)]
    public Task NewTextOfWhoHasThisManyInForce(int inForce)
    {
        AssertOptimized();
        return MeasureTheNewTextAsync(inForce, Times);
    }

    /// <summary>The one the CI runs, over a handful of items: the program still works when someone needs it.</summary>
    [DatabaseFact]
    public async Task ProgramRunsToItsEndOverAFewItems()
    {
        await MeasureTheSubmissionAsync(entries: 2, together: 2, times: 1);
        await MeasureTheEntryAsync(items: 4, together: 2, times: 1);
        await MeasureTheNewTextAsync(inForce: 2, times: 1);
    }

    private async Task MeasureTheSubmissionAsync(int entries, int together, int times)
    {
        await using var world = await World.CreateAsync();
        for (var entry = 0; entry < entries; entry++)
        {
            // Over a domain with no item yet, so that filling the glossary reads none.
            await RecordedAsync(world, Entry($"{entry}", "zqx exemplo ausente"));
            _ = await CheckAsync(world);
        }

        for (var time = 1; time <= times; time++)
        {
            var (took, events) = await TimedAsync(world, () => SubmitAsync(world, together, last: null));
            Say($"envio;verbetes={entries};vez={time};itens={together};segundos={Seconds(took)};eventos={events}");
        }

        string[] texts = [.. Enumerable.Range(0, together * 2).Select(_ => Text())];
        for (var time = 1; time <= times; time++)
        {
            var (took, _) = await TimedAsync(world, () => new ExampleWithholding(world.Source, world.Content).WithholdAsync(SubmissionWorld.Domain, null, texts, Token));
            Say($"conferencia-dos-exemplos;verbetes={entries};vez={time};textos={texts.Length};segundos={Seconds(took)}");
        }

        for (var time = 1; entries > 0 && time <= times; time++)
        {
            await SayTheResendAsync(world, Entry("0", "zqx exemplo ausente"), $"verbetes={entries};vez={time}");
        }
    }

    private async Task MeasureTheEntryAsync(int items, int together, int times)
    {
        await using var world = await World.CreateAsync();
        var (load, _) = await TimedAsync(world, async () =>
        {
            for (var sent = together; sent <= items; sent += together)
            {
                await SubmitAsync(world, together, sent == items ? InTheLast : null);
            }
        });
        Say($"carga;itens={items};segundos={Seconds(load)}");

        await SayTheChecksAsync(world, (items, times), "ausente", "zqx exemplo ausente", GlossaryEntryState.Holds);
        await SayTheChecksAsync(world, (items, times), "no-ultimo-item", InTheLast, GlossaryEntryState.Refused);
        for (var time = 1; time <= times; time++)
        {
            await SayTheResendAsync(world, Entry("ausente-1", "zqx exemplo ausente"), $"itens={items};vez={time}");
        }
    }

    /// <summary>A new text is the worst case: every one the person has in force is opened to be compared with it. The domain has no item, so the check of the example takes no part in it.</summary>
    private async Task MeasureTheNewTextAsync(int inForce, int times)
    {
        await using var world = await World.CreateAsync();
        var criteria = new CriterionDecisions(world.Source, world.Content);
        for (var text = 1; text <= inForce + times; text++)
        {
            var name = $"{text}";
            var (entry, _) = await TimedAsync(world, () => RecordedAsync(world, Entry(name, "zqx exemplo ausente")));
            Assert.Equal(GlossaryEntryState.Holds, (await CheckAsync(world)).State);
            var decided = CriterionOutcome.NotCuration;
            var (criterion, _) = await TimedAsync(world, async () =>
                decided = await criteria.RecordAsync(SubmissionWorld.Domain, Curator, new CriterionDraft($"zqx-pergunta-{name}", "zqx-decisao", "zqx-motivo"), Token));
            Assert.Equal(CriterionOutcome.Recorded, decided);
            if (text > inForce)
            {
                Say($"texto-novo;em-vigor={text - 1};verbete={Seconds(entry)};criterio={Seconds(criterion)}");
            }
        }
    }

    private async Task SayTheChecksAsync(World world, (int Items, int Times) of, string kind, string example, GlossaryEntryState ends)
    {
        var check = TimeSpan.Zero;
        for (var time = 1; time <= of.Times && check < Ceiling; time++)
        {
            var (answer, written) = await TimedAsync(world, () => RecordedAsync(world, Entry($"{kind}-{time}", example)));
            var (state, longest, memory) = (GlossaryEntryState.Checking, TimeSpan.Zero, 0L);
            (check, var events) = await TimedAsync(world, async () => (state, longest, memory) = await CheckAsync(world));
            Assert.Equal(ends, state);
            Say(
                $"verbete;itens={of.Items};exemplo={kind};vez={time};gravar={Seconds(answer)};eventos-ao-gravar={written};conferir={Seconds(check)};"
                + $"maior-passo={Seconds(longest)};eventos-ao-conferir={events};memoria-mb={memory / 1_048_576}");
        }
    }

    private async Task SayTheResendAsync(World world, GlossaryDraft entry, string of)
    {
        var outcome = GlossaryOutcome.Recorded;
        var (took, events) = await TimedAsync(world, async () => outcome = (await world.Entries.RecordAsync(SubmissionWorld.Domain, Curator, entry, Token)).Outcome);
        Assert.Equal(GlossaryOutcome.AlreadyRecorded, outcome);
        Say($"reenvio;{of};segundos={Seconds(took)};eventos={events}");
    }

    /// <summary>Checks the entry that waits to its end, as the worker does: what became of it, the longest step and the most memory the process held after one.</summary>
    private static async Task<(GlossaryEntryState State, TimeSpan Longest, long Memory)> CheckAsync(World world)
    {
        var (state, longest, memory) = (GlossaryEntryState.Checking, TimeSpan.Zero, 0L);
        while (state == GlossaryEntryState.Checking)
        {
            var clock = Stopwatch.StartNew();
            state = (await world.Checking.StepAsync(SubmissionWorld.Domain, Token))!.State;
            longest = clock.Elapsed > longest ? clock.Elapsed : longest;
            memory = Math.Max(memory, Environment.WorkingSet);
        }

        return (state, longest, memory);
    }

    private static async Task RecordedAsync(World world, GlossaryDraft entry) =>
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Entries.RecordAsync(SubmissionWorld.Domain, Curator, entry, Token)).Outcome);

    private static async Task SubmitAsync(World world, int items, string? last)
    {
        var start = new DateTimeOffset(2031, 3, 4, 8, 0, 0, TimeSpan.Zero);
        var messages = Enumerable.Range(0, items).Select(at =>
            $$"""{"id":"m{{at}}","remetente":"ZQX{{at % 2}}","instante":"{{start.AddMinutes(at):yyyy-MM-ddTHH:mm:ssZ}}","texto":"{{(at == items - 1 && last is not null ? last : Text())}}"}""");
        var request = SubmissionWorld.Request($$"""{"formato":"cdg-conversa/1","mensagens":[{{string.Join(',', messages)}}]}""");
        var outcome = await world.Service.SubmitAsync(request, Token);
        Assert.Equal(SubmissionState.Accepted, outcome.State);
    }

    /// <summary>About five hundred characters of words no list knows, drawn anew, so that no item repeats another.</summary>
    private static string Text()
    {
        var text = new StringBuilder("zqx");
        while (text.Length < 500)
        {
            _ = text.Append(' ').Append(RandomNumberGenerator.GetString("bcdfglmnprstv", 7));
        }

        return text.ToString();
    }

    private static GlossaryDraft Entry(string term, string example) => new($"zqx-termo-{term}", "zqx-sentido", "zqx-contexto", example);

    private static async Task<(TimeSpan Took, long Events)> TimedAsync(World world, Func<Task> act)
    {
        var before = await world.EventsAsync();
        var clock = Stopwatch.StartNew();
        await act();
        var took = clock.Elapsed;
        return (took, await world.EventsAsync() - before);
    }

    // A build without the optimizer says nothing about the one that is published.
    private static void AssertOptimized() => Assert.All(
        [typeof(CompositionRoot).Assembly, typeof(GlossaryEntries).Assembly],
        assembly => Assert.False(
            assembly.GetCustomAttributes(typeof(DebuggableAttribute), inherit: false).OfType<DebuggableAttribute>().Any(attribute => attribute.IsJITOptimizerDisabled),
            "Measure with --configuration Release."));

    private static string Seconds(TimeSpan took) => took.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);

    private void Say(string line) => output.WriteLine(line);

    /// <summary>A domain with who submits and who curates it, over a database of its own and connections that are kept.</summary>
    private sealed class World : IAsyncDisposable
    {
        private readonly ScratchDatabase database;

        internal World(ScratchDatabase database, NpgsqlDataSource source, ProtectedContent content)
        {
            this.database = database;
            Source = source;
            Content = content;
            Entries = new GlossaryEntries(source, content);
            Checking = new GlossaryChecking(source, content, CompositionRoot.ExampleCheckOf(source, content));
        }

        public NpgsqlDataSource Source { get; }

        public ProtectedContent Content { get; }

        public GlossaryEntries Entries { get; }

        public GlossaryChecking Checking { get; }

        public required SubmissionService Service { get; init; }

        public static async Task<World> CreateAsync()
        {
            var database = await ScratchDatabase.MigratedAsync();
            await database.RunAsOwnerAsync(
                "INSERT INTO public.domain (name) VALUES ('zqx-domain-a')",
                "INSERT INTO public.person (name, function_name) VALUES ('zqx-active', 'Anotação'), ('zqx-curadora', 'Curadoria do acervo')");
            await database.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
            var source = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { Pooling = true });
            Assert.Equal(CustodyOutcome.Appended, (await new CustodyChain(source).AppendAsync(CustodyEvent.RecoveryRehearsed(1, new string('0', 64)), Token)).Outcome);
            var conditions = OriginConditions.Of([SubmissionWorld.Strictest]);
            var content = SubmissionWorld.SealingOf(ReversalScreensWorld.Labels);
            var intake = SubmissionWorld.Intake(maxBytes: 100_000_000, conditions, content, source);
            return new World(database, source, content) { Service = new SubmissionService(intake, new IngestionBatches(source, conditions), source, new SubmissionLog()) };
        }

        public async Task<long> EventsAsync()
        {
            await using var command = Source.CreateCommand("SELECT count(*) FROM public.custody_event");
            return (long)(await command.ExecuteScalarAsync(Token))!;
        }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await database.DisposeAsync();
        }
    }
}
