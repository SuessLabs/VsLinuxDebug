using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Events;
using VsLinuxDebugger.Profiles;
using Xeno.VsLinuxDebug.OptionsPages;
using Task = System.Threading.Tasks.Task;

namespace VsLinuxDebugger
{
  /// <summary>This is the class that implements the package exposed by this assembly.</summary>
  /// <remarks>
  ///   <para>
  ///     The minimum requirement for a class to be considered a valid package for Visual Studio
  ///     is to implement the IVsPackage interface and register itself with the shell.
  ///     This package uses the helper classes defined inside the Managed Package Framework (MPF)
  ///     to do it: it derives from the Package class that provides the implementation of the
  ///     IVsPackage interface and uses the registration attributes defined in the framework to
  ///     register itself and its components with the shell. These attributes tell the pkgdef creation
  ///     utility what data to put into .pkgdef file.
  ///   </para>
  ///   <para>
  ///     To get loaded into VS, the package must be referred by &lt;Asset Type="Microsoft.VisualStudio.VsPackage" ...&gt; in .vsixmanifest file.
  ///   </para>
  /// </remarks>
  [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
  [Guid(DebuggerPackage.PackageGuidString)]
  [ProvideAutoLoad(Microsoft.VisualStudio.Shell.Interop.UIContextGuids80.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
  [ProvideAutoLoad(Microsoft.VisualStudio.Shell.Interop.UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
  [ProvideMenuResource("Menus.ctmenu", 1)]
  [ProvideOptionPage(typeof(OptionsPage), "Linux Debugger", "General", 0, 0, true)]
  [UnifiedSettings]
  public sealed partial class DebuggerPackage : AsyncPackage
  {
    /// <summary>Package GUID string.</summary>
    public const string PackageGuidString = "19f87f23-7a2c-4279-ac7c-c9267776bbf9";
    private const string ProfileKey = "VsLinuxDebugger.ActiveProfile";
    private SolutionProfile _selection = new SolutionProfile();

    public DebuggerPackage()
    {
      AddOptionKey(ProfileKey);
    }

    internal SolutionProfile CurrentSolution => KnownUIContexts.SolutionExistsContext.IsActive ? _selection : null;

    protected override void OnLoadOptions(string key, Stream stream)
    {
      if (key == ProfileKey)
        _selection.Load(stream);
      else
        base.OnLoadOptions(key, stream);
    }

    protected override void OnSaveOptions(string key, Stream stream)
    {
      if (key == ProfileKey)
        _selection.Save(stream);
      else
        base.OnSaveOptions(key, stream);
    }

    private void ResetSelection(object sender, EventArgs e) => _selection = new SolutionProfile();

    protected override void Dispose(bool disposing)
    {
      if (disposing)
        SolutionEvents.OnAfterCloseSolution -= ResetSelection;

      base.Dispose(disposing);
    }

    public OptionsPage VsixOptions => (OptionsPage)GetDialogPage(typeof(OptionsPage));

    /// <summary>
    /// Initialization of the package; this method is called right after the package is sited, so this is the place
    /// where you can put all the initialization code that rely on services provided by VisualStudio.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token to monitor for initialization cancellation, which can occur when VS is shutting down.</param>
    /// <param name="progress">A provider for progress updates.</param>
    /// <returns>A task representing the async work of package initialization, or an already completed task if there is none. Do not return null from this method.</returns>
    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
      // When initialized asynchronously, the current thread may be a background thread at this point.
      // Do any initialization that requires the UI thread after switching to the UI thread.
      await this.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
      SolutionEvents.OnAfterCloseSolution += ResetSelection;
      await Commands.InitializeAsync(this);
      VsixOptions.OpenProfiles = Commands.Instance.ManageProfiles;

      Logger.Init(this, OutputWindowType.Custom, VsixOptions.SwitchLinuxDbgOutput);
      Logger.Output("InitializeAsync");
    }
  }
}
