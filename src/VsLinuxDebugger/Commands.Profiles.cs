using System;
using System.ComponentModel.Design;
using System.Windows;
using Microsoft.VisualStudio.Shell;
using VsLinuxDebugger.Profiles;

namespace VsLinuxDebugger
{
  internal sealed partial class Commands
  {
    private ProfileStore _store;

    private ProfileStore Store => _store ??= new ProfileStore(
      () => RemoteProfile.Migrate(((DebuggerPackage)_package).VsixOptions));

    private SolutionProfile CurrentSolution => ((DebuggerPackage)_package).CurrentSolution;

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
        Store.Refresh();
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

      public override bool DynamicItemMatch(int cmdId)
      {
        MatchedCommandId = 0;
        if (cmdId < FirstId || _owner._store == null ||
            cmdId - FirstId >= _owner._store.Current.Profiles.Count)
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
            solution.Id = store.Current.Profiles[command.Index].Id;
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
            store.Refresh();

          var set = store.Current;
          var profile = set.Profiles[Index];
          Text = profile.Name.Replace("&", "&&");
          Checked = (_owner.CurrentSolution?.Id ?? set.ActiveProfileId) == profile.Id;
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
