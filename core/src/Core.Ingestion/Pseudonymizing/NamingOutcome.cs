namespace Core.Ingestion.Pseudonymizing;

/// <summary>What the conversation gives the names new to a message rerun (issue 958): their markers, or the refusal; neither when the service or a reading did not answer.</summary>
/// <param name="Names">The markers of the names and the groups of those that take a new one; none when refused or not answered.</param>
/// <param name="Refused">Whether a message may hold the person under another spelling, so that the message is refused.</param>
public sealed record NamingOutcome(ConversationNames? Names, bool Refused)
{
    /// <summary>The version of the model that answered the analysis the names were grouped by; none when the maps named them or the answer gave none it can keep.</summary>
    public string? ModelVersion { get; init; }

    /// <summary>The version of the contract the analysis the names were grouped by was asked under; none when the maps named them, with no analysis.</summary>
    public string? ContractVersion { get; init; }

    /// <summary>The service or a reading did not answer.</summary>
    public static NamingOutcome Unanswered => new(null, false);

    /// <summary>The message is refused.</summary>
    public static NamingOutcome Refusal => new(null, true);
}
