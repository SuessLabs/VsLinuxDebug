using System;
using System.ComponentModel.Design;
using System.Windows;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using VsLinuxDebugger.Extensions;
using VsLinuxDebugger.Profiles;

namespace VsLinuxDebugger
{
  internal sealed partial class Commands
  {
    private ProfileStore _store;

    private ProfileStore Store => _store ??= new ProfileStore(
      () => RemoteProfile.Migrate(((DebuggerPackage)_package).VsixOptions));

    private SolutionProfile CurrentSolution => ((DebuggerPackage)_package).CurrentSolution;

    private void RefreshProfiles()
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      Store.Refresh();
      var selection = CurrentSolution;
      if (selection == null)
        return;

      selection.Repository = RepositoryProfiles.Empty;
      var dte = (EnvDTE.DTE)Package.GetGlobalService(typeof(SDTE));
      var solution = dte.Solution;
      selection.Repository = RepositoryProfiles.Discover(solution.GetStartupProject()?.FullName, solution.FullName);
    }

    private static bool ConfirmTarget(string message) =>
      System.Windows.MessageBox.Show(Application.Current.MainWindow, message, "Linux Debugger — Repository profile",
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private bool ShowManager(SolutionProfile solution, bool deploying)
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      var dialog = new ProfileManager(Store, solution, deploying) { Owner = Application.Current.MainWindow };
      return dialog.ShowDialog() == true;
    }

    internal void ManageProfiles()
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      try
      {
        RefreshProfiles();
        ShowManager(CurrentSolution, false);
      }
      catch (Exception ex)
      {
        MessageBox(ex.Message, "Linux Debugger profiles");
      }
    }

    private sealed class ProfileCommand : OleMenuCommand
    {
      private const int FirstId = 0x2000;
      private readonly Commands _owner;

      internal ProfileCommand(Commands owner)
        : base(Select, new CommandID(CommandSet, FirstId))
      {
        _owner = owner;
        BeforeQueryStatus += Update;
      }

      private int Index => MatchedCommandId == 0 ? 0 : MatchedCommandId - FirstId;

      private RemoteProfile Item
      {
        get
        {
          var local = _owner.Store.Current.Profiles;
          return Index < local.Count ? local[Index] : _owner.CurrentSolution.Repository.Targets[Index - local.Count];
        }
      }

      public override bool DynamicItemMatch(int cmdId)
      {
        MatchedCommandId = 0;
        if (cmdId < FirstId || _owner._store == null ||
            cmdId - FirstId >= _owner._store.Current.Profiles.Count + (_owner.CurrentSolution?.Repository.Targets.Count ?? 0))
          return false;

        MatchedCommandId = cmdId;
        return true;
      }

      private static void Select(object sender, EventArgs args)
      {
        ThreadHelper.ThrowIfNotOnUIThread();
        var command = (ProfileCommand)sender;

        try
        {
          var store = command._owner.Store;
          var solution = command._owner.CurrentSolution;
          if (solution != null)
          {
            var target = command.Item;
            if (solution.Repository.CredentialName(target.Id) != null &&
                !solution.Approve(target, solution.Repository.CredentialsFor(target.Id, store.Current), ConfirmTarget))
              return;
            solution.Id = target.Id;
            return;
          }

          var next = store.Current.Copy();
          next.ActiveProfileId = next.Profiles[command.Index].Id;
          store.Commit(next);
        }
        catch (Exception ex)
        {
          command._owner.MessageBox(ex.Message, "Linux Debugger profiles");
        }
        finally
        {
          command.MatchedCommandId = 0;
        }
      }

      private void Update(object sender, EventArgs args)
      {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
          var store = _owner.Store;
          if (Index == 0)
            _owner.RefreshProfiles();

          var set = store.Current;
          var solution = _owner.CurrentSolution;
          var profile = Item;
          var prefix = solution?.Repository.CredentialName(profile.Id) == null ? "" : "[Repo] ";
          Text = prefix + profile.Name.Replace("&", "&&");
          Checked = (solution?.SelectedId(set) ?? set.ActiveProfileId) == profile.Id;
          Enabled = Visible = true;
        }
        catch (Exception)
        {
          Enabled = Checked = false;
          Text = "Profiles unavailable";
        }
        finally
        {
          MatchedCommandId = 0;
        }
      }
    }
  }
}
