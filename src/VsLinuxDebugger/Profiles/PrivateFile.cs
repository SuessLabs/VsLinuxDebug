using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace VsLinuxDebugger.Profiles
{
  internal static class PrivateFile
  {
    internal static void WriteNew(string path, byte[] content)
    {
      var security = new FileSecurity();
      security.SetAccessRuleProtection(true, false);
      security.AddAccessRule(
        new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,
        FileSystemRights.FullControl,
        AccessControlType.Allow));

      Directory.CreateDirectory(Path.GetDirectoryName(path));
      using var file = new FileStream(
        path,
        FileMode.CreateNew,
        FileSystemRights.Write,
        FileShare.None,
        bufferSize: 4096,
        FileOptions.None,
        security);

      file.Write(content, 0, content.Length);
    }
  }
}
