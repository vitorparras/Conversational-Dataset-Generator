using System.Collections.Concurrent;

namespace Core.Host.Marking;

/// <summary>
/// The openings of the form on the screen, kept in memory for a working day, up to a limit per person: the page carries only a random opening, and the load of the form stays here with the
/// person, the domain and the item it was shown for. An opening lost in a restart is unknown, and the screen gives the form back with what was marked and a new one.
/// </summary>
internal sealed class OpenedForms
{
    private readonly FormTokens<OpenedForm> openings;

    private readonly ConcurrentDictionary<(long Reader, long? Item), Task> keeping = new();

    internal OpenedForms(TimeProvider time) => openings = new FormTokens<OpenedForm>(time);

    /// <summary>Keeps the load the form was served with and gives the opening that names it.</summary>
    internal string Open(ServedForm target, string load) => openings.Keep(target, new OpenedForm(load));

    /// <summary>The form opened, when it is known, unexpired, and was shown to the same person for the same item of the same domain; otherwise none.</summary>
    internal OpenedForm? Of(string? opening, ServedForm asked) => openings.Of(opening, asked);

    /// <summary>Keeps a draft after the ones of the person on the same item that came before it, since each is added to the last; a page reloaded meanwhile waits for it, with
    /// <see cref="KeptAsync"/>.</summary>
    internal async Task<T> KeepingAsync<T>(long reader, long? item, Func<Task<T>> keep)
    {
        var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = Task.CompletedTask;
        _ = keeping.AddOrUpdate((reader, item), turn.Task, (_, last) =>
        {
            before = last;
            return turn.Task;
        });
        try
        {
            await before;
            return await keep();
        }
        finally
        {
            _ = keeping.TryRemove(new((reader, item), turn.Task));
            turn.SetResult();
        }
    }

    /// <summary>Waits for the drafts of the person on the item being kept now, the ones that come meanwhile included, however they end.</summary>
    internal async Task KeptAsync(ServedForm target, CancellationToken cancellationToken)
    {
        while (keeping.TryGetValue((target.Reader, target.Item), out var kept))
        {
            await kept.WaitAsync(cancellationToken);
        }
    }
}
