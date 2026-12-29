using System.Security.Cryptography;

namespace Core.Export.Writing;

/// <summary>The mark that tells one delivery from the others.</summary>
public static class DeliveryMark
{
    /// <summary>A new mark: only consonants, so that it never looks like a document nor a name, and with more combinations than anyone could guess.</summary>
    public static string Draw() => RandomNumberGenerator.GetString("BCDFGHJKLMNPQRSTVWXZ", 12);
}
