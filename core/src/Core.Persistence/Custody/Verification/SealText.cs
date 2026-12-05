using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace Core.Persistence.Custody.Verification;

/// <summary>
/// The forms of a seal in text, in one line: <c>CDG-SELO-2|installation|moment|events|digest|code|check</c> for a seal an installation signed, and <c>CDG-SELO-1|moment|events|digest|check</c>
/// for one without the identifier. The check is the first four bytes of the SHA-256 of the text before it, in lowercase hexadecimal, so that a digit altered or lost in copying, or a text
/// cut short, is not read as another seal.
/// </summary>
internal static class SealText
{
    private const string Form = "CDG-SELO-1";
    private const string SignedForm = "CDG-SELO-2";
    private const char Bar = '|';
    private const string MomentFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private const int Fields = 5;
    private const int SignedFields = 7;
    private const int InstallationField = 1;
    private const int CodeField = 5;
    private const int MomentField = 1;
    private const int CountField = 2;
    private const int DigestField = 3;
    private const int CheckBytes = 4;
    private const int CheckLength = CheckBytes * 2;
    private const int DigestLength = ChainDigest.Length * 2;

    internal static string Format(ChainSeal seal)
    {
        var body = seal.Installation is { } installation ? Claim(seal, installation) + Bar + seal.Code : Form + Bar + ChainOf(seal);
        return body + Bar + CheckOf(body);
    }

    /// <summary>What the code of an installation covers: the whole seal as that installation writes it.</summary>
    internal static string Claim(ChainSeal seal, string installation) => SignedForm + Bar + installation + Bar + ChainOf(seal);

    internal static SealReading Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return SealReading.Refused(SealProblem.Empty);
        }

        var fields = text.Trim().Split(Bar);
        var signed = fields[0] == SignedForm;
        if (!signed && fields[0] != Form)
        {
            return SealReading.Refused(SealProblem.UnknownForm);
        }

        if (fields.Length != (signed ? SignedFields : Fields) || fields[^1].Length != CheckLength)
        {
            return SealReading.Refused(SealProblem.Incomplete);
        }

        var reading = ReadChain(signed ? fields[InstallationField..] : fields, CheckOf(string.Join(Bar, fields[..^1])));
        return signed && reading.Seal is { } seal ? SealReading.Of(seal.Signed(fields[InstallationField], fields[CodeField])) : reading;
    }

    private static string ChainOf(ChainSeal seal)
    {
        var moment = XmlConvert.ToString(seal.SealedAt.UtcDateTime, XmlDateTimeSerializationMode.Utc);
        return string.Create(CultureInfo.InvariantCulture, $"{moment}{Bar}{seal.Events}{Bar}{seal.Digest}");
    }

    private static SealReading ReadChain(string[] fields, string check)
    {
        if (!DateTimeOffset.TryParseExact(fields[MomentField], MomentFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var moment))
        {
            return SealReading.Refused(SealProblem.Moment);
        }

        if (!IsCount(fields[CountField], out var events))
        {
            return SealReading.Refused(SealProblem.Count);
        }

        if (!IsDigest(fields[DigestField]))
        {
            return SealReading.Refused(SealProblem.Digest);
        }

        return string.Equals(fields[^1], check, StringComparison.Ordinal)
            ? SealReading.Of(ChainSeal.Of(moment, events, Convert.FromHexString(fields[DigestField])))
            : SealReading.Refused(SealProblem.Check);
    }

    private static bool IsCount(string field, out long events) =>
        long.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out events) && string.Equals(events.ToString(CultureInfo.InvariantCulture), field, StringComparison.Ordinal);

    private static bool IsDigest(string field) => field.Length == DigestLength && field.All(IsLowerHex);

    private static bool IsLowerHex(char character) => character is (>= '0' and <= '9') or (>= 'a' and <= 'f');

    internal static string CheckOf(string body) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)).AsSpan(0, CheckBytes));
}
