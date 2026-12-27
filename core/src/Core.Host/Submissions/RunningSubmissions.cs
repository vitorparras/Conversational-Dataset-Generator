using Core.Persistence.Ingestion;

namespace Core.Host.Submissions;

/// <summary>
/// The submissions this process is taking in, in memory alone, so that after a restart none is running. The chain says that a submission ended; this list says whether one that did not end
/// goes on or was interrupted. A submission that another process takes in, the rehearsal of the recovery, is not here, and its batch is told interrupted while it runs.
/// </summary>
internal sealed class RunningSubmissions
{
    private readonly Lock gate = new();
    private readonly HashSet<Run> current = [];
    private long started;

    /// <summary>Enters a submission in the list, before its batch is opened; it leaves when the answer is disposed of.</summary>
    internal Run Start()
    {
        var run = new Run(gate, current);
        lock (gate)
        {
            _ = current.Add(run);
            started++;
        }

        return run;
    }

    /// <summary>The list as it is now, to be taken before the batches are read, so that a submission that ends or begins during the reading is not told interrupted.</summary>
    internal Glance Look()
    {
        lock (gate)
        {
            return new Glance([.. current.Select(run => run.Batch).OfType<long>()], current.Any(run => run.Batch is null), started, Look);
        }
    }

    /// <summary>One submission in the list.</summary>
    internal sealed class Run : IDisposable
    {
        private readonly Lock gate;
        private readonly HashSet<Run> current;

        internal Run(Lock gate, HashSet<Run> current) => (this.gate, this.current) = (gate, current);

        /// <summary>The batch the submission opened; null while it opens it.</summary>
        internal long? Batch { get; private set; }

        /// <summary>Says which batch the submission opened.</summary>
        internal void Opened(long batch)
        {
            lock (gate)
            {
                Batch = batch;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (gate)
            {
                _ = current.Remove(this);
            }
        }
    }

    /// <summary>What the list held at one moment.</summary>
    internal sealed class Glance
    {
        private readonly HashSet<long> batches;
        private readonly bool opening;
        private readonly long started;
        private readonly Func<Glance> look;

        internal Glance(HashSet<long> batches, bool opening, long started, Func<Glance> look) =>
            (this.batches, this.opening, this.started, this.look) = (batches, opening, started, look);

        /// <summary>How far the submission of a batch went, the batch read after this moment: interrupted only when no submission of this process can be the one that opened it.</summary>
        internal SubmissionStanding Of(BatchEntry batch)
        {
            if (!batch.Unfinished)
            {
                return SubmissionStanding.Ended;
            }

            return opening || batches.Contains(batch.Id) || look().started != started ? SubmissionStanding.Recording : SubmissionStanding.Interrupted;
        }
    }
}
