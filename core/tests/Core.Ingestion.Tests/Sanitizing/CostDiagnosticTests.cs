using System.Diagnostics;
using System.Globalization;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>A temporary reading of the growth on the runner: the old and the new rounds, with and without load, and a quadratic count, reported as the failure.</summary>
[Collection(IdentifierStepCostTests.Clock)]
public sealed class CostDiagnosticTests
{
    private const int Repetitions = 25;

    private static readonly (string Unit, int Length, bool Removed)[] Cases =
        [("​", 450_000, false), ("1-", 15_000, true), ("1;", 1_000, false), ("1 ", 12_000, true)];

    [Fact]
    public void Diagnostic()
    {
        var lines = new List<string>
        {
            Line("a antigo+carga", Cases.Select(c => Sample(c, Old, loaded: true))),
            Line("b novo+carga", Cases.Select(c => Sample(c, IdentifierStepCostTests.Growth, loaded: true))),
            Line("c novo", Cases.Select(c => Sample(c, IdentifierStepCostTests.Growth, loaded: false))),
            Line("d quadratico+carga", [Quadratic(loaded: true)]),
            Line("d quadratico", [Quadratic(loaded: false)]),
        };

        Assert.Fail("diag906\n" + string.Join('\n', lines));
    }

    private static (double[] Ratios, int Gen2) Sample((string Unit, int Length, bool Removed) c, Func<Func<double>, Func<double>, double> protocol, bool loaded)
    {
        var (shortRun, longRun) = (IdentifierStepCostTests.Run(c.Unit, c.Length), IdentifierStepCostTests.Run(c.Unit, 8 * c.Length));
        var marker = $"ok [documento]{c.Unit[1..]} fim";
        var (shortOut, longOut) = c.Removed ? (marker, marker) : (shortRun, longRun);
        return Repeated(protocol, () => IdentifierStepCostTests.Reading(shortRun, shortOut), () => IdentifierStepCostTests.Reading(longRun, longOut), loaded);
    }

    private static (double[] Ratios, int Gen2) Quadratic(bool loaded)
    {
        var (shortText, longText) = (Text(4_000), Text(32_000));
        return Repeated(IdentifierStepCostTests.Growth, () => Pairs(shortText), () => Pairs(longText), loaded);
    }

    private static (double[] Ratios, int Gen2) Repeated(Func<Func<double>, Func<double>, double> protocol, Func<double> single, Func<double> eightfold, bool loaded)
    {
        using var load = loaded ? new Load() : null;
        var gen2 = 0;
        double Counted()
        {
            var before = GC.CollectionCount(2);
            var elapsed = eightfold();
            gen2 += GC.CollectionCount(2) - before;
            return elapsed;
        }

        var ratios = Enumerable.Range(0, Repetitions).Select(_ => protocol(single, Counted)).ToArray();
        return (ratios, gen2);
    }

    private static double Old(Func<double> single, Func<double> eightfold)
    {
        var shortest = Enumerable.Range(0, 3).Min(_ => single());
        var longest = double.MaxValue;
        for (var attempt = 0; attempt < 3 && longest / shortest > 40; attempt++)
        {
            longest = Math.Min(longest, eightfold());
        }

        return longest / shortest;
    }

    private static char[] Text(int length) => [.. Enumerable.Range(0, length).Select(at => (char)('a' + (at % 7)))];

    private static double Pairs(char[] text)
    {
        var clock = Stopwatch.StartNew();
        var pairs = 0L;
        for (var i = 0; i < text.Length; i++)
        {
            for (var j = i + 1; j < text.Length; j++)
            {
                pairs += text[i] == text[j] ? 1 : 0;
            }
        }

        var elapsed = clock.Elapsed.TotalMilliseconds;
        Assert.True(pairs > 0);
        return elapsed;
    }

    private static string Line(string name, IEnumerable<(double[] Ratios, int Gen2)> samples) =>
        $"{name}: " + string.Join(" | ", samples.Select(s => string.Create(
            CultureInfo.InvariantCulture,
            $"{s.Ratios.Count(r => r > 40)}/{s.Ratios.Length} max={s.Ratios.Max():F1} p95={s.Ratios.Order().ElementAt(23):F1} min={s.Ratios.Min():F1} gen2={s.Gen2}")));

    private sealed class Load : IDisposable
    {
        private readonly CancellationTokenSource stop = new();
        private readonly Thread[] threads;

        public Load()
        {
            threads = [.. Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(Burn) { IsBackground = true })];
            foreach (var thread in threads)
            {
                thread.Start();
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            foreach (var thread in threads)
            {
                thread.Join();
            }

            stop.Dispose();
        }

        private void Burn()
        {
            var kept = new byte[64][];
            var clock = Stopwatch.StartNew();
            var at = 0;
            while (!stop.IsCancellationRequested)
            {
                if (((clock.ElapsedMilliseconds / 300) & 1) == 1)
                {
                    _ = stop.Token.WaitHandle.WaitOne(300 - (int)(clock.ElapsedMilliseconds & 255));
                    continue;
                }

                at = (at + 1) & 63;
                kept[at] = new byte[at == 0 ? 128_000 : 8_000];
            }

            GC.KeepAlive(kept);
        }
    }
}
