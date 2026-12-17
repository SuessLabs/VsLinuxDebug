using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using VsLinuxDebugger.Core;
using Xeno.VsLinuxDebug.OptionsPages;

namespace VsLinuxDebugger.Profiles
{
  public sealed class RemoteProfile
  {
    public string HostIp { get; set; } = "127.0.0.1";
    public int HostPort { get; set; } = 22;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; }
    public bool RemoteDebugDisplayGui { get; set; }
    public string RemoteDebugDisplayNumber { get; set; } = ":0";
    public string RemoteDeployBasePath { get; set; } = "./VSLinuxDbg";
    public string RemoteDotNetPath { get; set; } = Constants.DefaultDotNetPath;
    public string RemoteVsDbgRootPath { get; set; } = Constants.DefaultVsdbgBasePath;
    public string UserGroupName { get; set; } = "";
    public string UserName { get; set; } = "pi";
    public string UserPass { get; set; }
    public bool UserPrivateKeyEnabled { get; set; }
    public string UserPrivateKeyPassword { get; set; }
    public string UserPrivateKeyPath { get; set; }
    public bool UseSSHExeEnabled { get; set; } = true;

    internal static RemoteProfile Migrate(OptionsPage page) => new RemoteProfile
    {
      Name = "Default",
      HostIp = page.HostIp,
      HostPort = page.HostPort,
      UserName = page.UserName,
      UserGroupName = page.UserGroupName,
      UserPass = page.UserPass,
      UserPrivateKeyEnabled = page.UserPrivateKeyEnabled,
      UserPrivateKeyPath = string.IsNullOrWhiteSpace(page.UserPrivateKeyPath)
        ? OptionsPage.DefaultPrivateKeyPath
        : page.UserPrivateKeyPath,
      UserPrivateKeyPassword = page.UserPrivateKeyPassword,
      UseSSHExeEnabled = page.UseSSHExeEnabled,
      RemoteDeployBasePath = page.RemoteDeployBasePath,
      RemoteDotNetPath = page.RemoteDotNetPath,
      RemoteVsDbgRootPath = page.RemoteVsDbgRootPath,
      RemoteDebugDisplayGui = page.RemoteDebugDisplayGui,
      RemoteDebugDisplayNumber = page.RemoteDebugDisplayNumber
    };

    internal RemoteProfile Copy() => (RemoteProfile)MemberwiseClone();

    internal UserOptions ForDeployment(OptionsPage page)
    {
      Validate();
      if (UserPrivateKeyEnabled && !File.Exists(UserPrivateKeyPath))
        throw new InvalidDataException($"Choose an existing private key for {Name}.");

      return new UserOptions
      {
        DeleteLaunchJsonAfterBuild = page.DeleteLaunchJsonAfterBuild,
        LocalPLinkPath = page.PLinkPath,
        LocalSwitchLinuxDbgOutput = page.SwitchLinuxDbgOutput,
        UseCommandLineArgs = page.UseCommandLineArgs,
        HostIp = HostIp,
        HostPort = HostPort,
        UserName = UserName,
        UserGroupName = UserGroupName,
        UserPass = UserPass ?? "",
        UserPrivateKeyEnabled = UserPrivateKeyEnabled,
        UserPrivateKeyPath = UserPrivateKeyPath,
        UserPrivateKeyPassword = UserPrivateKeyPassword,
        UseSSHExeEnabled = UseSSHExeEnabled,
        RemoteDeployBasePath = RemoteDeployBasePath,
        RemoteDotNetPath = RemoteDotNetPath,
        RemoteVsDbgBasePath = RemoteVsDbgRootPath,
        RemoteDebugDisplayGui = RemoteDebugDisplayGui,
        RemoteDebugDisplayNumber = RemoteDebugDisplayNumber
      };
    }

    // Values used by the existing command-line and remote shell adapters must be single tokens.
    internal void Validate()
    {
      if (string.IsNullOrWhiteSpace(Name) || Name.Any(char.IsControl))
        throw new InvalidDataException("Enter a profile name.");

      Name = Name.Trim();
      void Check(bool valid, string field)
      {
        if (!valid)
          throw new InvalidDataException($"Check {field} in profile “{Name}”.");
      }

      bool Matches(string value, string pattern) => Regex.IsMatch(value ?? "", @"\A" + pattern + @"\z");

      bool PathToken(string value) => Matches(value, @"[a-zA-Z0-9_./~][a-zA-Z0-9_./+-]*")
        && !value.Split('/').Contains("..");

      Check(Uri.CheckHostName(HostIp) != UriHostNameType.Unknown && Matches(HostIp, @"[\w.:][\w.:-]*"), "SSH host");
      Check(HostPort >= 1 && HostPort <= 65535, "SSH port (1–65535)");
      Check(Matches(UserName, @"[\w.][\w.-]*"), "user name");
      Check(string.IsNullOrEmpty(UserGroupName) || Matches(UserGroupName, @"[\w.][\w.-]*"), "group name");
      Check(PathToken(RemoteDeployBasePath) && RemoteDeployBasePath.Trim('/', '.', '~').Length > 0, "upload folder");
      Check(PathToken(RemoteVsDbgRootPath), "debugger folder");
      Check(PathToken(RemoteDotNetPath), ".NET executable");
      Check(string.IsNullOrEmpty(RemoteDebugDisplayNumber) || Matches(RemoteDebugDisplayNumber, @"[\w.:-]+"), "X11 display");
      Check(
        string.IsNullOrEmpty(UserPrivateKeyPath) ||
        (Matches(UserPrivateKeyPath, @"[A-Za-z]:\\[^""\r\n:]+") && UserPrivateKeyPath.IndexOfAny(Path.GetInvalidPathChars()) < 0),
        "local private key path");
    }
  }
}
