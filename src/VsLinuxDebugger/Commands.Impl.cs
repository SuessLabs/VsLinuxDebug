using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using VsLinuxDebugger.Core;
using VsLinuxDebugger.Profiles;
using Xeno.VsLinuxDebug.OptionsPages;

namespace VsLinuxDebugger
{
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Its annoying")]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD200:Avoid async void methods", Justification = "Its annoying")]
  internal sealed partial class Commands
  {
    /// <summary>Wire-up menu item to event handlers</summary>
    /// <remarks>See `DebuggerPackage.vsct` for menu item builder.</remarks>
    /// <param name="cmd">Command invoked by user.</param>
    private void CreateVsMenu(OleMenuCommandService cmd)
    {
      AddMenuItem(cmd, CommandIds.CmdBuildDeployOnly, SetMenuTextAndVisibility, OnBuildDeployAsync);
      AddMenuItem(cmd, CommandIds.CmdBuildDeployDebug, SetMenuTextAndVisibility, OnBuildDeployDebugAsync);
      AddMenuItem(cmd, CommandIds.CmdBuildDeployLaunch, SetMenuTextAndVisibility, OnBuildDeployLaunchAsync);

      ////AddMenuItem(cmd, CommandIds.CmdPublishDebug, SetMenuTextAndVisibility, OnPublishDebugAsyc);
      AddMenuItem(cmd, CommandIds.CmdDebugOnly, SetMenuTextAndVisibility, OnDebugOnlyAsync);

      AddMenuItem(cmd, CommandIds.CmdShowLog, SetMenuTextAndVisibility, OnShowLog);
      AddMenuItem(cmd, CommandIds.CmdShowSettings, SetMenuTextAndVisibility, OnShowSettings);
      AddMenuItem(cmd, CommandIds.CmdManageProfiles, null, (s, e) => ManageProfiles());
      cmd.AddCommand(new ProfileCommand(this));
    }

    /////// <summary>Override standard button text with.</summary>
    /////// <param name="commandId">Command Id.</param>
    /////// <returns>Text to display.</returns>
    ////public string GetMenuText(int commandId)
    ////{
    ////  switch (commandId)
    ////  {
    ////    case CommandIds.CmdBuildDeployOnly: return "Build and Deploy";
    ////    case CommandIds.CmdBuildDeployDebug: return "Build, Deploy and Debug";
    ////
    ////    case CommandIds.CmdBuildDeployLaunch: return "Build, Deploy and Launch";
    ////    case CommandIds.CmdDebugOnly: return "Debug Only";
    ////    ////case CommandIds.CmdPublishOnly: return "Publish Only";
    ////    ////case CommandIds.CmdPublishDebug: return "Publish and Debug";
    ////    case CommandIds.CmdShowLog: return "Show Log";
    ////    case CommandIds.CmdShowSettings: return "Settings";
    ////    default: return $"Unknown CommandId ({commandId})";
    ////  }
    ////}
    private async Task<bool> ExecuteBuildAsync(BuildOptions buildOptions)
    {
      await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

      var success = true;

      UserOptions options;
      try
      {
        RefreshProfiles();
        var solution = CurrentSolution;
        var active = solution == null ? Store.Current.Active : solution.Resolve(Store.Current);
        if (active == null)
        {
          if (!ShowManager(solution, true) || solution != CurrentSolution)
            return false;

          RefreshProfiles();
          active = solution.Resolve(Store.Current);
          if (active == null)
            return false;
        }

        var repositoryTarget = solution?.Repository.CredentialName(active.Id) != null;
        if (repositoryTarget)
        {
          var credentials = solution.Repository.CredentialsFor(active.Id, Store.Current);
          if (!solution.Approve(active, credentials, ConfirmTarget) || solution != CurrentSolution)
            return false;
          active = RepositoryProfiles.Bind(active, credentials);
        }

        options = active.ForDeployment(((DebuggerPackage)_package).VsixOptions);
        options.IsRepositoryTarget = repositoryTarget;
        if (solution != null)
          solution.Id = active.Id;
        Logger.Output($"Active profile: {active.Name} ({active.HostIp}:{active.HostPort})");
      }
      catch (Exception ex)
      {
        MessageBox(ex.Message, "Linux Debugger profiles");
        return false;
      }

      using (var dbg = new RemoteDebugger(options))
      {
        if (!dbg.IsProjectValid())
        {
          Logger.Output("No C# startup project/solution loaded.");
          success = false;
        }

        if (success && !await dbg.BeginAsync(buildOptions))
        {
          Logger.Output("Failed to perform actions.");
          success = false;
        }
      }

      return success;
    }

    private async void OnBuildDeployAsync(object sender, EventArgs e)
    {
      await ExecuteBuildAsync(BuildOptions.Build | BuildOptions.Deploy);
    }

    private async void OnBuildDeployDebugAsync(object sender, EventArgs e)
    {
      await ExecuteBuildAsync(BuildOptions.Build | BuildOptions.Deploy | BuildOptions.Debug);
    }

    private async void OnBuildDeployLaunchAsync(object sender, EventArgs e)
    {
      await ExecuteBuildAsync(BuildOptions.Build | BuildOptions.Deploy | BuildOptions.Launch);
    }

    private async void OnDebugOnlyAsync(object sender, EventArgs e)
    {
      await ExecuteBuildAsync(BuildOptions.Build | BuildOptions.Debug);
    }

    private void OnShowLog(object sender, EventArgs e)
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      Logger.Show();
    }

    private void OnShowSettings(object sender, EventArgs e)
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      _package.ShowOptionPage(typeof(OptionsPage));
    }

    private void SetMenuTextAndVisibility(object sender, EventArgs e)
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      if (sender is OleMenuCommand cmd)
        cmd.Enabled = cmd.CommandID.ID != CommandIds.CmdDebugOnly && cmd.CommandID.ID != CommandIds.CmdBuildDeployLaunch;
    }

    /// <summary>VS Menu Command IDs. This must be insync with .vsct values.</summary>
    private sealed class CommandIds
    {
      public const int CmdBuildDeployDebug = 0x1002;
      public const int CmdBuildDeployLaunch = 0x1006;
      public const int CmdBuildDeployOnly = 0x1001;
      public const int CmdDebugOnly = 0x1003;
      ////public const int CmdPublishOnly = 0x1006;
      ////public const int CmdPublishDebug= 0x1007;

      public const int CmdManageProfiles = 0x1007;
      public const int CmdShowLog = 0x1004;
      public const int CmdShowSettings = 0x1005;
      public const int LinuxRemoteMainMenu = 0x1000;
      public const int RemoteMainMenuGroupLevel1 = 0x1100;
      public const int RemoteMainMenuGroupLevel2 = 0x1200;
    }
  }
}
