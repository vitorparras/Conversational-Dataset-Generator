namespace Core.Persistence.Content.Opinions;

/// <summary>What became of the request of an opinion, or of its reading; nothing is written nor recorded but when it was done.</summary>
public enum OpinionOutcome
{
    /// <summary>It was done, with its event.</summary>
    Done,

    /// <summary>The person has no function in the domain that does it, by a grant in force.</summary>
    WithoutFunction,

    /// <summary>The domain has no such campaign, or none at all.</summary>
    NotFound,

    /// <summary>The chain did not take the event, so nothing is handed over.</summary>
    NotRecorded,
}
