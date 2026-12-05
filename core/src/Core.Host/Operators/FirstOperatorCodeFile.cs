using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Core.Host.Operators;

/// <summary>The file that hands the code of the first person to whoever administers the server (issue 759): only the account of the core reads it, and on Windows the administrators too.</summary>
internal sealed class FirstOperatorCodeFile
{
    internal const string Name = "primeira-pessoa.codigo";

    private readonly string path;

    internal FirstOperatorCodeFile(string folder)
    {
        path = Path.Combine(folder, Name);
    }

    /// <summary>Writes the code in a new file, already protected when it is created, in the place of the one of an earlier start.</summary>
    internal void Write(string code)
    {
        File.Delete(path);
        using var stream = OperatingSystem.IsWindows() ? CreateOnWindows() : new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
        stream.Write(Encoding.ASCII.GetBytes(code + "\n"));
    }

    internal void Delete() => File.Delete(path);

    [SupportedOSPlatform("windows")]
    private FileStream CreateOnWindows()
    {
        using var process = WindowsIdentity.GetCurrent();
        var access = new FileSecurity();
        access.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        access.AddAccessRule(new FileSystemAccessRule(process.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        access.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null), FileSystemRights.FullControl, AccessControlType.Allow));
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, bufferSize: 1, FileOptions.None, access);
    }
}
