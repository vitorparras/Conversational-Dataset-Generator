namespace Core.Export.Writing;

/// <summary>An item that leaves, as it is recorded; the numbers of the conversation and of the content only group the items and are never written.</summary>
public sealed record DatasetItem
{
    public required string Code { get; init; }
    public long? Conversation { get; init; }
    public int? Position { get; init; }

    /// <summary>The position, in the same conversation, of the message it answers.</summary>
    public int? RepliesTo { get; init; }

    /// <summary>The moment of the message as it is recorded; the writer moves it by the days of the content.</summary>
    public DateTimeOffset? SaidAt { get; init; }
    public string? AuthorMarker { get; init; }
    public required string Form { get; init; }
    public required string Text { get; init; }

    /// <summary>What items of equal content share; none when no other item repeats it.</summary>
    public long? RepeatedContent { get; init; }
    public required string SanitizationVersion { get; init; }
    public string? ModelVersion { get; init; }
}
