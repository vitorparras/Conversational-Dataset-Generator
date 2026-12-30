using System.Text;
using Core.Platform.Keys;

namespace Core.Persistence.Content.Sealing;

/// <summary>
/// The one way protected content reaches the database and comes back: each row has a key of its own, drawn for it and wrapped under the label <c>&lt;purpose&gt;/&lt;domain&gt;/v&lt;n&gt;</c>
/// of the newest generation of the domain that the database registered and the installation loaded, and under the epoch of its custody file, and what the row holds sealed is sealed by that
/// key. It is opened only if the labels the envelopes carry are the purpose of the column and the domain of the row. Anything in a protected column that this path did not seal is refused when read.
/// </summary>
public sealed class ProtectedContent
{
    private readonly DerivationLabels loaded;
    private readonly ItemKeys keys;
    private readonly IReadOnlySet<string> registered;
    private readonly IReadOnlySet<string> revoked;

    /// <summary>The path draws the keys of the rows with <paramref name="keys"/>, under the labels the installation loaded, among those <paramref name="registered"/> in the database.</summary>
    public ProtectedContent(DerivationLabels loaded, ItemKeys keys, IReadOnlySet<string> registered)
        : this(loaded, keys, registered, new HashSet<string>(StringComparer.Ordinal))
    {
    }

    /// <summary>As above, except that a label in <paramref name="revoked"/> seals nothing new: the newest generation not revoked is used, and what it sealed is opened all the same.</summary>
    public ProtectedContent(DerivationLabels loaded, ItemKeys keys, IReadOnlySet<string> registered, IReadOnlySet<string> revoked)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(revoked);
        this.loaded = loaded;
        this.keys = keys;
        this.registered = registered;
        this.revoked = revoked;
    }

    /// <summary>The key of a new row of the domain, for the purpose of the column; a domain with no label loaded for the purpose is a defect of the caller.</summary>
    public ItemSealing Begin(ProtectedColumn column, int domainId)
    {
        ArgumentNullException.ThrowIfNull(column);
        var label = NewestLabel(column.Purpose, domainId);
        return new ItemSealing { Created = keys.Create(label.Text), Label = label };
    }

    /// <summary>Fails as <see cref="Begin"/> would when the domain has no label loaded for the purpose of the column, before any row is at stake.</summary>
    internal void RequireLabel(ProtectedColumn column, int domainId) => _ = NewestLabel(column.Purpose, domainId);

    /// <summary>
    /// The text of a value read from the column of the domain, with the key its row keeps; a value or a key that is not of this purpose and domain,
    /// or does not authenticate, is refused, never read as empty.
    /// </summary>
    public string Open(ProtectedColumn column, int domainId, ReadOnlySpan<byte> stored, ContentKey key)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(key);
        var label = Checked(column, domainId, stored);
        _ = Checked(column, domainId, key.Wrapped.Span);
        using var item = keys.Unwrap(key.Epoch, key.Wrapped.Span);
        return Encoding.UTF8.GetString(EnvelopeCipher.OpenWith(item.AsSpan(), label.Text, stored));
    }

    /// <summary>The text sealed for the column of a row that keeps its key: the key the row stores seals again, under its label, so the content changes and the key does not.</summary>
    internal SealedContent Reseal(ProtectedColumn column, int domainId, ContentKey key, string text)
    {
        var label = Checked(column, domainId, key.Wrapped.Span);
        using var item = keys.Unwrap(key.Epoch, key.Wrapped.Span);
        return new SealedContent(column, domainId, EnvelopeCipher.SealWith(item.AsSpan(), label.Text, Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>The labels an envelope and the wrapped key of its row say they were sealed under, which nothing yet proves: what a reading asks before it records anything.</summary>
    public static IReadOnlyList<string> LabelsCarried(ReadOnlySpan<byte> stored, ContentKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var labels = new string[2];
        labels[0] = EnvelopeCipher.LabelOf(stored);
        labels[1] = EnvelopeCipher.LabelOf(key.Wrapped.Span);
        return labels;
    }

    /// <summary>Whether the installation loaded the label, so that what is sealed under it can be opened.</summary>
    public bool IsLoaded(string label) => loaded.Holds(label);

    private DerivationLabel Checked(ProtectedColumn column, int domainId, ReadOnlySpan<byte> bytes)
    {
        var label = LabelOf(bytes);
        if (label.Purpose != column.Purpose || label.DomainId != domainId)
        {
            throw new EnvelopeRefusedException($"The envelope was not sealed for the purpose and the domain of {column.Table}.{column.Name}.");
        }

        return loaded.Holds(label.Text) ? label : throw new EnvelopeRefusedException($"The label '{label.Text}' of the envelope is not among the loaded ones.");
    }

    private static DerivationLabel LabelOf(ReadOnlySpan<byte> stored) =>
        DerivationLabel.TryParse(EnvelopeCipher.LabelOf(stored), out var label)
            ? label
            : throw new EnvelopeRefusedException("The label in the header is not a derivation label.");

    private DerivationLabel NewestLabel(LabelPurpose purpose, int domainId) =>
        NewestOf(loaded, text => registered.Contains(text) && !revoked.Contains(text), purpose, domainId);

    internal static DerivationLabel NewestOf(DerivationLabels loaded, Func<string, bool> usable, LabelPurpose purpose, int domainId) =>
        loaded.All
            .Select(text => DerivationLabel.TryParse(text, out var label) ? label : null)
            .OfType<DerivationLabel>()
            .Where(label => label.Purpose == purpose && label.DomainId == domainId && usable(label.Text))
            .MaxBy(label => label.Version)
        ?? throw new InvalidOperationException($"No derivation label is loaded for the purpose {purpose} and the domain {domainId}.");
}
