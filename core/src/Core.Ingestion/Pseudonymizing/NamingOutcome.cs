namespace Core.Ingestion.Pseudonymizing;

/// <summary>What the conversation gives the names new to a message rerun (issue 958): their markers, or the refusal; neither when the service or a reading did not answer.</summary>
/// <param name="Names">The markers of the names and the groups of those that take a new one; none when refused or not answered.</param>
/// <param name="Refused">Whether a message may hold the person under another spelling, so that the message is refused.</param>
public sealed record NamingOutcome(ConversationNames? Names, bool Refused)
{
    /// <summary>The service or a reading did not answer.</summary>
    public static NamingOutcome Unanswered { get; } = new(null, false);

    /// <summary>The message is refused.</summary>
    public static NamingOutcome Refusal { get; } = new(null, true);
}
