using Core.Ingestion.Deciding;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>The items of a conversation rerun, in the order they came in, and what opens the other messages, each with its event (issue 958).</summary>
/// <param name="Items">The items of the conversation, emptied ones among them.</param>
/// <param name="MapOf">The entries of a map, by its id; none when it did not open.</param>
/// <param name="Raw">The raw text of an item; none when it did not open.</param>
/// <param name="Occurrences">The occurrences of an item, as the steps read them; none when they did not open or were never decided.</param>
public sealed record MessageReading(
    IReadOnlyList<ConversationItem> Items,
    Func<long, CancellationToken, Task<IReadOnlyList<MessageEntry>?>> MapOf,
    Func<long, CancellationToken, Task<string?>> Raw,
    Func<long, CancellationToken, Task<IReadOnlyList<DecidedOccurrence>?>> Occurrences);
