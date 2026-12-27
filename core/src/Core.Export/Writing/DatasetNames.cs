namespace Core.Export.Writing;

/// <summary>The names things have outside: the code of an item, and for what has none, the code of the first item of it that leaves.</summary>
internal sealed record DatasetNames
{
    private readonly HashSet<string> _undecidable;
    private readonly HashSet<string> _leaving;
    private readonly Dictionary<long, string> _conversations;
    private readonly Dictionary<long, string> _contents;

    internal DatasetNames(DatasetContent content)
    {
        _undecidable = content.Selection.Undecidable.ToHashSet(StringComparer.Ordinal);
        _leaving = content.Selection.Items.ToHashSet(StringComparer.Ordinal);
        if (content.Items.Count != _leaving.Count || !_leaving.SetEquals(content.Items.Select(item => item.Code)))
        {
            throw new ArgumentException("The items gathered are not the ones that may leave.", nameof(content));
        }

        Missing = [.. content.Selection.LeftOut.Where(reason => reason.Name is ExportItem.Emptied or ExportItem.Stricter)];
        _conversations = FirstOf(content.Items.OrderBy(item => item.Position).ThenBy(item => item.Code, StringComparer.Ordinal), item => item.Conversation);
        _contents = FirstOf(content.Items.OrderBy(item => item.Code, StringComparer.Ordinal), item => item.RepeatedContent);
    }

    /// <summary>How many items of the campaign are in no file, by reason.</summary>
    internal IReadOnlyList<ExportCount> Missing { get; }

    /// <summary>How many items of the campaign are in some file.</summary>
    internal int Named => _leaving.Count + _undecidable.Count;

    internal bool IsLeaving(string? code) => code is not null && _leaving.Contains(code);

    internal bool IsUndecidable(string? code) => code is not null && _undecidable.Contains(code);

    /// <summary>The code when some file has the item, and none when it has not, so that nothing points to what is missing.</summary>
    internal string? Known(string? code) => IsLeaving(code) || IsUndecidable(code) ? code : null;

    internal string? ConversationOf(long? conversation) => conversation is { } number ? _conversations.GetValueOrDefault(number) : null;

    internal string? RepeatedBy(DatasetItem item) => item.RepeatedContent is { } number && _contents[number] != item.Code ? _contents[number] : null;

    private static Dictionary<long, string> FirstOf(IEnumerable<DatasetItem> ordered, Func<DatasetItem, long?> groupOf) =>
        ordered.Where(item => groupOf(item) is not null).GroupBy(item => groupOf(item)!.Value).ToDictionary(group => group.Key, group => group.First().Code);
}
