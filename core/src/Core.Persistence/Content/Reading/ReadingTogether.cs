using System.Security.Cryptography;
using Core.Platform.Keys;

namespace Core.Persistence.Content.Reading;

/// <summary>One answer of a reading of many texts recorded together: the item, how its reading ended and, only when it was read, what opens the text.</summary>
internal sealed record ReadingTogether(long Item, ContentReadOutcome Outcome)
{
    /// <summary>Opens the text; it throws, as every opening does, when the envelope was changed.</summary>
    public Func<string>? Open { get; init; }

    /// <summary>The text; none when it was not read, or was changed and no longer opens.</summary>
    public string? TextOrNone()
    {
        try
        {
            return Open?.Invoke();
        }
        catch (Exception refused) when (refused is EnvelopeRefusedException or CryptographicException)
        {
            return null;
        }
    }
}
