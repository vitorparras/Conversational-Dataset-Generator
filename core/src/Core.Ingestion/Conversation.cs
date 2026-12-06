namespace Core.Ingestion;

/// <summary>A sequence of messages with authorship and time order; the messages are in the order of their moments, never of their place in the file.</summary>
public sealed class Conversation : Material
{
    /// <summary>The conversation holds the messages, by moment; only the conference of the form makes one.</summary>
    /// <param name="messages">The messages, in the order of their moments.</param>
    /// <param name="placed">Where each unit of the file stands among the messages, in the order of the file.</param>
    /// <exception cref="ArgumentException">The places are not one for each message.</exception>
    internal Conversation(IReadOnlyList<Message> messages, IReadOnlyList<int> placed)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(placed);
        if (placed.Count != messages.Count)
        {
            throw new ArgumentException("The places are not one for each message.", nameof(placed));
        }

        Messages = messages;
        Placed = placed;
    }

    /// <inheritdoc />
    public override MaterialForm Form => MaterialForm.Conversation;

    /// <summary>The messages, in the order of their moments.</summary>
    public IReadOnlyList<Message> Messages { get; }

    /// <summary>Where each unit of the file stands among the messages, in the order of the file, as the conference placed it.</summary>
    internal IReadOnlyList<int> Placed { get; }

    /// <summary>Only how many messages there are.</summary>
    public override string ToString() => $"Conversation {{ Messages = {Messages.Count} }}";
}
