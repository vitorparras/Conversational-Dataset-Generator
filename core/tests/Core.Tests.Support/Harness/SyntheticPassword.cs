using System.Security.Cryptography;

namespace Core.Tests.Support.Harness;

/// <summary>A password for a test, made when the test runs and never written in the code.</summary>
public static class SyntheticPassword
{
    /// <summary>The marker ZQX- and 16 hexadecimal digits: long enough for the password rule, and a new value at each call.</summary>
    public static string New() => "ZQX-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
}
