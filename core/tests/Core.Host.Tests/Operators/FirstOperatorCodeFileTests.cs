using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Core.Host.Operators;

namespace Core.Host.Tests.Operators;

/// <summary>The file of the code of the first person (issue 759): nobody but the account of the core, and on Windows the administrators, reads it, whatever stood in its place.</summary>
public sealed class FirstOperatorCodeFileTests : IDisposable
{
    private const string Code = "ZQXCODIGO7590";

    private readonly TemporaryDirectory folder = new();

    private string Written => Path.Combine(folder.Path, FirstOperatorCodeFile.Name);

    public void Dispose() => folder.Dispose();

    [Fact]
    public void TheFileOfAnEarlierStartGivesWayToAProtectedOneThatIsDeletedAfterwards()
    {
        File.WriteAllText(Written, "zqx-antigo");
        var file = new FirstOperatorCodeFile(folder.Path);

        file.Write(Code);

        Assert.Equal(Code, File.ReadAllText(Written).Trim());
        if (OperatingSystem.IsWindows())
        {
            Assert.Empty(ReadersOnWindows().Except(Allowed()));
        }
        else
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Written));
        }

        file.Delete();
        Assert.False(File.Exists(Written));
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<string> Allowed()
    {
        using var process = WindowsIdentity.GetCurrent();
        return [process.User!.Value, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null).Value];
    }

    [SupportedOSPlatform("windows")]
    private IEnumerable<string> ReadersOnWindows() =>
        new FileInfo(Written).GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference.Value);
}
