using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Core.Host.Marking;

/// <summary>
/// The openings of the form on the screen, kept in memory for a working day, up to a limit per person: the page carries only a random opening, and the load of the form stays here with the
/// person, the domain and the item it was shown for. An opening lost in a restart is unknown, and the screen gives the form back with what was marked and a new one.
/// </summary>
internal sealed class OpenedForms
{
    private readonly FormTokens<OpenedForm> openings;

    private readonly FormTokens<string> notices;

    private readonly ConcurrentDictionary<(long Reader, long? Item, long? Batch), Task> turns = new();

    internal OpenedForms(TimeProvider time) => (openings, notices) = (new FormTokens<OpenedForm>(time), new FormTokens<string>(time));

    /// <summary>What names the cookies of the drafts, drawn when the server starts as the sendings awaited live only until it stops, so a page loaded after a restart waits for none from before.</summary>
    // Reading the key of the installation for it would cost each page one reading.
    internal byte[] Secret { get; init; } = RandomNumberGenerator.GetBytes(32);

    /// <summary>Keeps the load the form was served with and gives the opening that names it.</summary>
    internal string Open(ServedForm target, string load) => openings.Keep(target, new OpenedForm(load));

    /// <summary>The form opened, when it is known, unexpired, and was shown to the same person for the same item of the same domain; otherwise none.</summary>
    internal OpenedForm? Of(string? opening, ServedForm asked) => openings.Of(opening, asked);

    /// <summary>Whether an annotation was recorded from the opening, which is of the person; not of one unknown, expired or of anybody else.</summary>
    internal bool HasRecorded(string? opening, long reader) => openings.OfReader(opening, reader) is { Recorded: true };

    /// <summary>The opening the person recorded from, the one sent first and then any other that recorded the same item, the recordings under way included; none when none did.</summary>
    internal async Task<string?> RecordedAsync(string? sent, ServedForm asked)
    {
        foreach (var opening in openings.TokensOf(asked).OrderByDescending(opening => opening == sent))
        {
            if (openings.Of(opening, asked) is { } opened && await opened.HasRecordedAsync() && (opening == sent || opened.RecordedWhole is false))
            {
                return opening;
            }
        }

        return null;
    }

    /// <summary>Keeps that the person is to be told the notice, with nothing of what it is about, and gives what proves it in the address of the screen that tells it.</summary>
    internal string Told(string notice, long reader) => notices.Keep(new ServedForm(reader, Domain: 0, Item: null), notice);

    /// <summary>Whether the proof is of that notice to the person; not when it is unknown, expired, of another notice or of anybody else.</summary>
    internal bool Tells(string notice, string? proof, long reader) => notices.OfReader(proof, reader) == notice;

    /// <summary>Keeps a draft after the ones of the person on the same item that came before it, since each is added to the last; a page reloaded meanwhile waits for it, with
    /// <see cref="KeptAsync"/>.</summary>
    internal Task<T> KeepingAsync<T>(long reader, long? item, Func<Task<T>> keep) => InTurnAsync((reader, item, null), keep);

    /// <summary>Opens texts of a material after the openings of the person on it that came before, so that a page sent twice at once finds, the second time, the readings of the first.</summary>
    internal Task<T> ReadingAsync<T>(long reader, long batch, Func<Task<T>> read) => InTurnAsync((reader, null, batch), read);

    /// <summary>Waits for the drafts of the person on the item being kept now, the ones that come meanwhile included, however they end.</summary>
    internal async Task KeptAsync(ServedForm target, CancellationToken cancellationToken)
    {
        while (turns.TryGetValue((target.Reader, target.Item, null), out var kept))
        {
            await kept.WaitAsync(cancellationToken);
        }
    }

    private async Task<T> InTurnAsync<T>((long Reader, long? Item, long? Batch) of, Func<Task<T>> step)
    {
        var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = Task.CompletedTask;
        _ = turns.AddOrUpdate(of, turn.Task, (_, last) =>
        {
            before = last;
            return turn.Task;
        });
        try
        {
            await before;
            return await step();
        }
        finally
        {
            _ = turns.TryRemove(new(of, turn.Task));
            turn.SetResult();
        }
    }
}
