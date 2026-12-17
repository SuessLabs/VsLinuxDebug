using System;
using System.IO;
using Microsoft.VisualStudio.Shell;

namespace Xeno.VsLinuxDebug.OptionsPages
{
  // Emit the VS 2026 registration while compiling against the VS 2022 SDK.
  internal sealed class UnifiedSettingsAttribute : RegistrationAttribute
  {
    private const string Manifest = @"SettingsManifests\{" + VsLinuxDebugger.DebuggerPackage.PackageGuidString + "}";
    private const string Page = @"ToolsOptionsPages\Linux Debugger\General";

    public override void Register(RegistrationContext context)
    {
      using (var page = context.CreateKey(Page))
      {
        page.SetValue("IsInUnifiedSettings", 1);
        page.SetValue("UnifiedSettingsCategoryMoniker", "linuxDebugger.general");
      }

      using (var key = context.CreateKey(Manifest))
      {
        key.SetValue(null, context.ComponentType.FullName);
        key.SetValue("ManifestPath", Path.Combine(context.ComponentPath, "LinuxDebugger.registration.json"));
        key.SetValue("CacheTag", DateTime.UtcNow.Ticks);
      }
    }

    public override void Unregister(RegistrationContext context)
    {
      context.RemoveKey(Manifest);
      // ProvideOptionPage owns the page key and removes it on uninstall.
    }
  }
}
