using Core.Boundary.Text;
using Core.Ingestion.Pseudonymizing;

namespace Core.Tests.Properties.Pseudonymizing;

/// <summary>
/// The one table of markers in use of an installation, shared by the conversations of every domain, with the real draw. Two draws of eight digits hardly ever meet, so the first markers each
/// conversation draws are held by another one by the time it asks.
/// </summary>
/// <param name="met">How many markers drawn for each conversation another one holds already.</param>
internal sealed class Installation(int met)
{
    private readonly HashSet<string> held = new(StringComparer.Ordinal);

    private readonly PseudonymSwap swap =
        new(new TextBoundaries(), (inUseElsewhere, known) => new ConversationMarkers(new MarkerDraw(), inUseElsewhere, known));

    /// <summary>The markers another conversation won first, in every conversation so far.</summary>
    internal List<string> Lost { get; } = [];

    /// <summary>The messages of a conversation pseudonymized, whose markers are then held.</summary>
    internal IReadOnlyList<Pseudonymized> Pseudonymize(DrawnConversation conversation)
    {
        var left = met;
        var swapped = swap.SwapConversation(conversation.Requests(), marker =>
        {
            if (left > 0 && held.Add(marker.Text))
            {
                left--;
                Lost.Add(marker.Text);
            }

            return held.Contains(marker.Text);
        });
        held.UnionWith(MarkersOf(swapped));
        return swapped;
    }

    /// <summary>Every marker the maps of the messages hold.</summary>
    internal static HashSet<string> MarkersOf(IEnumerable<Pseudonymized> messages) =>
        messages.SelectMany(message => message.Entries).Select(entry => entry.Marker.Text).ToHashSet(StringComparer.Ordinal);
}
