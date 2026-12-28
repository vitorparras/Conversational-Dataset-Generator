using System.Collections.Concurrent;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>What is told of the last production of each request, kept only while this process lives: a production that a stopped process left is made from the start, and is told again.</summary>
internal sealed class ReleaseProgress
{
    private readonly ConcurrentDictionary<long, ReleaseProgressNote> notes = new();

    internal void Tell(OpenExportRun run, ReleaseProgressNote note) => notes[run.Request] = note with { Run = run.Id };

    /// <summary>What is known of the production of the request; none when nothing is.</summary>
    internal ReleaseProgressNote? Of(long request, long run) => notes.TryGetValue(request, out var note) && note.Run == run ? note : null;
}
