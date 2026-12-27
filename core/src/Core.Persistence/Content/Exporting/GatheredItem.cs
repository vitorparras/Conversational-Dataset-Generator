namespace Core.Persistence.Content.Exporting;

/// <summary>An item that leaves whole.</summary>
/// <param name="Code">The code drawn for it.</param>
/// <param name="Form">The form it was accommodated into.</param>
public sealed record GatheredItem(string Code, string Form)
{
    /// <summary>Its place in its material, and the place there of the message it answers.</summary>
    public int? Position { get; init; }

    /// <inheritdoc cref="Position" />
    public int? RepliesTo { get; init; }

    /// <summary>The moment of the message as it is recorded, which nobody outside may be told before it is moved.</summary>
    public DateTimeOffset? SaidAt { get; init; }

    /// <summary>The marker that stands for who wrote it.</summary>
    public string? AuthorMarker { get; init; }

    /// <summary>What items of equal content share; none when it repeats no other.</summary>
    public long? RepeatedContent { get; init; }

    /// <summary>The version of the sanitizer its text went through.</summary>
    public required string SanitizationVersion { get; init; }

    /// <summary>The version of the model that analysed it.</summary>
    public string? ModelVersion { get; init; }

    /// <summary>Its pseudonymized text.</summary>
    public string Text { get; init; } = string.Empty;
}
