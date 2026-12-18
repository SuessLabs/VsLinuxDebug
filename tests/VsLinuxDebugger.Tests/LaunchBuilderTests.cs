using System.IO;
using System.Text.Json;
using VsLinuxDebugger.Core;
using Xunit;

namespace VsLinuxDebugger.Tests
{
  public class LaunchBuilderTests
  {
    private readonly UserOptions options = new UserOptions
    {
      HostIp = "dev.example.test",
      HostPort = 2222,
      UserName = "tester",
      UserPass = "synthetic-password",
      RemoteDeployBasePath = @"/opt\apps",
      RemoteDotNetPath = "/usr/bin/dotnet",
      RemoteVsDbgBasePath = "~/.vs-debugger",
      UseSSHExeEnabled = true,
    };

    [Theory]
    [InlineData(null, ":0")]
    [InlineData(" ", ":0")]
    [InlineData(":2", ":2")]
    public void GuiLaunchSetsDisplayBeforeDebugger(string display, string expected)
    {
      options.RemoteDebugDisplayGui = true;
      options.RemoteDebugDisplayNumber = display;
      using var json = JsonDocument.Parse(CreateBuilder().BuildLaunchJson());

      Assert.Contains($"DISPLAY={expected} ~/.vs-debugger/vs2022/vsdbg",
        json.RootElement.GetProperty("adapterArgs").GetString());
    }

    [Fact]
    public void LaunchUsesProjectDirectoryAndAssemblyFileName()
    {
      var builder = CreateBuilder();
      Assert.Equal("/opt/apps/Example App/Example.Service.dll", builder.RemoteDeployAssemblyFilePath);

      using var json = JsonDocument.Parse(builder.BuildLaunchJson());
      var config = Assert.Single(json.RootElement.GetProperty("configurations").EnumerateArray());

      Assert.Equal("coreclr", config.GetProperty("type").GetString());
      Assert.Equal("launch", config.GetProperty("request").GetString());
      Assert.Equal("/usr/bin/dotnet", config.GetProperty("program").GetString());
      Assert.Equal("/opt/apps/Example App", config.GetProperty("cwd").GetString());
      Assert.Equal("Example.Service.dll", Assert.Single(config.GetProperty("args").EnumerateArray()).GetString());
      Assert.False(config.TryGetProperty("stopAtEntry", out _));
    }

    [Fact]
    public void LoggingUsesRemoteProjectFolder()
    {
      var builder = CreateBuilder();
      builder.ProjectName = "Service";
      using var json = JsonDocument.Parse(builder.BuildLaunchJson(vsdbgLogging: true));

      Assert.Contains("--engineLogging=/opt/apps/Service/_vsdbg.log",
        json.RootElement.GetProperty("adapterArgs").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpenSshIncludesOnlyEnabledIdentityAndOmitsSecrets(bool useKey)
    {
      options.UserPrivateKeyEnabled = useKey;
      options.UserPrivateKeyPath = @"C:\Test Keys\id_ed25519";
      options.UserPrivateKeyPassword = "synthetic-passphrase";
      using var json = JsonDocument.Parse(CreateBuilder().BuildLaunchJson());
      var root = json.RootElement;

      Assert.Equal("ssh.exe", root.GetProperty("adapter").GetString());
      var args = root.GetProperty("adapterArgs").GetString();

      Assert.Contains("-p 2222 -T tester@dev.example.test", args);
      Assert.Contains("~/.vs-debugger/vs2022/vsdbg", args);
      Assert.DoesNotContain("synthetic", root.GetRawText());
      Assert.DoesNotContain("DISPLAY=", args);
      Assert.DoesNotContain("--engineLogging", args);

      if (useKey)
        Assert.Contains("-i \"C:\\Test Keys\\id_ed25519\"", args);
      else
        Assert.DoesNotContain("id_ed25519", args);
    }

    [Fact]
    public void PlinkUsesBundledExecutableAndPlinkPortSyntax()
    {
      options.UseSSHExeEnabled = false;
      options.UserPass = "test\"value";
      using var json = JsonDocument.Parse(CreateBuilder().BuildLaunchJson());
      var root = json.RootElement;

      Assert.Equal("plink.exe", Path.GetFileName(root.GetProperty("adapter").GetString()));
      Assert.Contains("-ssh -pw \"test\\\"value\" -P 2222 -T tester@dev.example.test",
        root.GetProperty("adapterArgs").GetString());
    }

    private LaunchBuilder CreateBuilder() => new LaunchBuilder(options)
    {
      ProjectName = "Example App",
      AssemblyName = "Example.Service",
    };
  }
}
