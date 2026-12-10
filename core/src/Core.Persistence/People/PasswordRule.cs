using System.Collections.Frozen;

namespace Core.Persistence.People;

/// <summary>What a new password must be: not empty, at least fifteen characters, each Unicode code point counted once, and none of the common passwords listed with the store, in any case.</summary>
public static class PasswordRule
{
    private const int MinimumLength = 15;
    private const string ListResource = "People/common-passwords.txt";

    private static readonly FrozenSet<string> Common = LoadCommon();

    /// <summary>The refusal the password meets, or null when it may be set.</summary>
    /// <param name="password">The new password.</param>
    public static PersonResult? Judge(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            return PersonRefusals.PasswordInvalid();
        }

        return password.EnumerateRunes().Count() < MinimumLength || Common.Contains(password) ? PersonRefusals.PasswordWeak() : null;
    }

    private static FrozenSet<string> LoadCommon()
    {
        using var stream = typeof(PasswordRule).Assembly.GetManifestResourceStream(ListResource)
            ?? throw new InvalidOperationException("The list of common passwords is not in the build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }
}
