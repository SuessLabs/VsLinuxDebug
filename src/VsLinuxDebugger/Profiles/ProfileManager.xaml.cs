using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace VsLinuxDebugger.Profiles
{
  public partial class ProfileManager : Window
  {
    private readonly ProfileSet _draft;
    private readonly Dictionary<string, byte[]> _pendingKeys = new Dictionary<string, byte[]>();
    private readonly SolutionProfile _solution;
    private readonly ProfileStore _store;
    private RemoteProfile _editing;
    private bool _isBusy;

    internal ProfileManager(ProfileStore store, SolutionProfile solution, bool deploying)
    {
      InitializeComponent();

      _store = store;
      _solution = solution;
      _draft = store.Current.Copy();

      if (solution != null)
      {
        Title += " — Current solution";
        _draft.ActiveProfileId = solution.SelectedId(_draft);

        if (solution.Resolve(_draft) == null)
        {
          SelectionNotice.Visibility = Visibility.Visible;
          SelectionNotice.Text = "The profile saved for this solution is unavailable. Select a profile and click Set as Active Profile."
            + (deploying ? " Click OK to continue deployment or Cancel to stop." : "");
        }
      }

      ShowProfiles(AllProfiles.FirstOrDefault(p => p.Id == _draft.ActiveProfileId) ?? _draft.Profiles.First());
      Closing += (s, e) => e.Cancel = _isBusy;
    }

    private IEnumerable<RemoteProfile> AllProfiles => _draft.Profiles.Concat(Repository.Targets);
    private RepositoryProfiles Repository => _solution?.Repository ?? RepositoryProfiles.Empty;

    /// <summary>Adds a new remote profile with the default name after reading the current field values.</summary>
    /// <param name="sender">The object that raised the event.</param>
    /// <param name="e">The event data.</param>
    private void Add(object sender, RoutedEventArgs e)
    {
      ReadFields();
      Insert(new RemoteProfile { Name = "New profile" });
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
      var picker = new OpenFileDialog { Title = "Select an SSH private key" };
      if (picker.ShowDialog(this) == true)
        KeyPath.Text = picker.FileName;
    }

    private void Duplicate(object sender, RoutedEventArgs e)
    {
      ReadFields();
      Insert(_editing.Copy());
    }

    private void Error(Exception ex) => MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <summary>Exports selected profiles to a JSON archive file chosen by the user.</summary>
    /// <remarks>
    ///   Prompts for export options and destination, validates key-related constraints and archive size limits,
    ///   writes the archive atomically, and restores the UI enabled state when the operation completes.
    /// </remarks>
    /// <param name="sender">The object that raised the event.</param>
    /// <param name="e">The event data associated with the export action.</param>
    private async void ExportAsync(object sender, RoutedEventArgs e)
    {
      try
      {
        ReadFields();

        var dialog = new ArchiveDialog(_draft.Profiles) { Owner = this };
        if (dialog.ShowDialog() != true)
          return;

        var picker = new SaveFileDialog { Filter = "Profile archives (*.json)|*.json", FileName = "linuxdbg-profiles.json" };
        if (picker.ShowDialog(this) != true)
          return;

        var selection = dialog.Selected;
        var paths = dialog.IncludePaths.IsChecked == true;
        var passwords = dialog.IncludePasswords.IsChecked == true;
        var keys = dialog.IncludeKeys.IsChecked == true;
        var secret = dialog.Secret;

        if (_draft.Profiles.Any(p => string.Equals(p.UserPrivateKeyPath, picker.FileName, StringComparison.OrdinalIgnoreCase)))
          throw new InvalidDataException("Choose a different file from your SSH key.");

        if (keys && selection.Any(p => p.UserPrivateKeyEnabled && _pendingKeys.ContainsKey(p.UserPrivateKeyPath ?? "")))
          throw new InvalidDataException("Save imported keys with OK before exporting them.");

        _isBusy = true;
        IsEnabled = false;
        var content = await Task.Run(() => ProfileArchive.Export(selection, paths, passwords, keys, secret));

        if (content.Length > 16 * 1024 * 1024)
          throw new InvalidDataException("The export exceeds 16 MB. Select fewer profiles.");

        ProfileStore.WriteAtomic(picker.FileName, content, File.Exists(picker.FileName));
      }
      catch (Exception ex) { Error(ex); }
      finally
      {
        _isBusy = false;
        IsEnabled = true;
      }
    }

    /// <summary>
    ///   Imports profiles from a selected JSON archive, including encrypted content and associated private keys, and
    ///   displays the first imported profile.
    /// </summary>
    /// <remarks>
    ///   Prompts for an archive password when required, enforces a 16 MB archive size limit, and
    ///   updates the UI enabled state while the import runs. Exceptions are handled and reported internally.
    /// </remarks>
    /// <param name="sender">Source of the routed event.</param>
    /// <param name="e">Routed event data.</param>
    private async void ImportAsync(object sender, RoutedEventArgs e)
    {
      try
      {
        var picker = new OpenFileDialog { Filter = "Profile archives (*.json)|*.json" };
        if (picker.ShowDialog(this) != true)
          return;

        // Validate the archive size before reading it to avoid memory pressure.
        if (new FileInfo(picker.FileName).Length > 16 * 1024 * 1024)
          throw new InvalidDataException("The profile archive exceeds 16 MB.");

        var archive = ProfileArchive.Parse(File.ReadAllBytes(picker.FileName));
        string password = null;
        if (archive.EncryptedProfiles != null)
        {
          var prompt = new ArchiveDialog(null) { Owner = this };
          if (prompt.ShowDialog() != true)
            return;

          password = prompt.Secret;
        }

        _isBusy = true;
        IsEnabled = false;

        var data = await Task.Run(() => archive.Open(password));
        ReadFields();

        foreach (var p in data.Profiles)
        {
          if (data.PrivateKeys != null && data.PrivateKeys.TryGetValue(p.Id, out var bytes))
          {
            p.UserPrivateKeyPath = Path.Combine(
              Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
              "SuessLabs",
              "VsLinuxDebugger",
              "Keys",
              Guid.NewGuid().ToString("N"));

            _pendingKeys.Add(p.UserPrivateKeyPath, bytes);
          }

          _draft.Add(p);
        }

        ShowProfiles(data.Profiles[0]);
      }
      catch (Exception ex) { Error(ex); }
      finally
      {
        _isBusy = false;
        IsEnabled = true;
      }
    }

    private void Insert(RemoteProfile p)
    {
      _draft.Add(p);
      ShowProfiles(p);
      ProfileName.Focus();
      ProfileName.SelectAll();
    }

    private void ReadFields()
    {
      var p = _editing;
      if (p == null || Repository.CredentialName(p.Id) != null)
        return;

      p.HostIp = Host.Text.Trim();
      p.HostPort = int.TryParse(Port.Text, out var port) ? port : 0;
      p.UserName = User.Text.Trim();
      p.UserGroupName = Group.Text.Trim();
      p.UserPass = Password.Password;
      p.UserPrivateKeyEnabled = UseKey.IsChecked == true;
      p.UserPrivateKeyPath = KeyPath.Text.Trim();
      p.UserPrivateKeyPassword = Passphrase.Password;
      p.UseSSHExeEnabled = UseSsh.IsChecked == true;
      p.RemoteDeployBasePath = Upload.Text.Trim();
      p.RemoteDotNetPath = DotNet.Text.Trim();
      p.RemoteVsDbgRootPath = DebuggerFolder.Text.Trim();
      p.RemoteDebugDisplayGui = Gui.IsChecked == true;
      p.RemoteDebugDisplayNumber = Display.Text.Trim();
    }

    private void RefreshLabels()
    {
      foreach (ListBoxItem item in Sidebar.Items)
      {
        var p = (RemoteProfile)item.Tag;
        var source = Repository.CredentialName(p.Id) == null ? "" : "[Repo] ";
        item.Content = (p.Id == _draft.ActiveProfileId ? "✓  " : "     ") + source + p.Name;
      }

      ActivateButton.IsEnabled = _editing.Id != _draft.ActiveProfileId;
      RemoveButton.IsEnabled = Editor.IsEnabled && _draft.Profiles.Count > 1;
      DuplicateButton.IsEnabled = Editor.IsEnabled;
      var active = AllProfiles.FirstOrDefault(p => p.Id == _draft.ActiveProfileId);
      var prefix = Repository.CredentialName(_draft.ActiveProfileId) == null ? "" : "[Repo] ";
      ActiveLabel.Text = active == null ? "No active profile" : "Active   " + prefix + active.Name;
    }

    /// <summary>Remove profile.</summary>
    /// <param name="sender">Source of the routed event.</param>
    /// <param name="e">Routed event data.</param>
    private void Remove(object sender, RoutedEventArgs e)
    {
      if (_draft.Profiles.Count <= 1)
        return;

      var next = _draft.Profiles.First(p => p != _editing);
      var active = _draft.ActiveProfileId == _editing.Id;
      if (active && _solution != null)
      {
        MessageBox.Show(this, "Set another profile as active for this solution before removing this one.");
        return;
      }

      var message = $"Remove “{_editing.Name}”?" + (active ? $" “{next.Name}” will become active." : "");
      if (MessageBox.Show(this, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        return;

      _draft.Profiles.Remove(_editing);
      if (active)
        _draft.ActiveProfileId = next.Id;

      ShowProfiles(AllProfiles.FirstOrDefault(p => p.Id == _draft.ActiveProfileId) ?? next);
    }

    /// <summary>Rename profile.</summary>
    /// <param name="sender">Source of the routed event.</param>
    /// <param name="e">Routed event data.</param>
    private void Rename(object sender, TextChangedEventArgs e)
    {
      if (_editing == null || Repository.CredentialName(_editing.Id) != null)
        return;

      _editing.Name = ProfileName.Text.Trim();
      RefreshLabels();
    }

    /// <summary>Save profile.</summary>
    /// <param name="sender">Source of the routed event.</param>
    /// <param name="e">Routed event data.</param>
    private void Save(object sender, RoutedEventArgs e)
    {
      var created = new List<string>();
      try
      {
        ReadFields();
        if (Repository.CredentialName(_draft.ActiveProfileId) == null)
          _draft.Validate();
        else
          _draft.ValidateProfiles();

        foreach (var key in _pendingKeys.Where(k => _draft.Profiles.Any(p => p.UserPrivateKeyPath == k.Key)))
        {
          ProfileArchive.RestoreKey(key.Key, key.Value);
          created.Add(key.Key);
        }

        if (_solution == null)
          _store.Commit(_draft);
        else
          _solution.Commit(_store, _draft);

        DialogResult = true;
      }
      catch (Exception ex)
      {
        foreach (var path in created)
        {
          try { File.Delete(path); }
          catch (IOException) { /* Leave the restricted key in place. */ }
        }

        Error(ex);
      }
    }

    private void SelectProfile(object sender, SelectionChangedEventArgs e)
    {
      if (!(Sidebar.SelectedItem is ListBoxItem item))
        return;

      ReadFields();

      var p = (RemoteProfile)item.Tag;
      _editing = p;
      var reference = Repository.CredentialName(p.Id);
      Editor.IsEnabled = reference == null;
      RepositoryNotice.Visibility = reference == null ? Visibility.Collapsed : Visibility.Visible;
      if (reference != null)
      {
        RepositoryNotice.Text = $"Read-only target from {Repository.Source}\nLocal credentials: {reference}";
        var credential = _draft.Profiles.FirstOrDefault(local =>
          string.Equals(local.Name, reference, StringComparison.OrdinalIgnoreCase));
        if (credential == null)
          RepositoryNotice.Text += " (missing). Add a local profile with this name.";
        else
        {
          p = p.Copy();
          p.UserPrivateKeyEnabled = credential.UserPrivateKeyEnabled;
          p.UseSSHExeEnabled = credential.UseSSHExeEnabled;
        }
      }

      ProfileName.Text = p.Name;
      Host.Text = p.HostIp;
      Port.Text = p.HostPort.ToString();
      User.Text = p.UserName;
      Group.Text = p.UserGroupName;
      Password.Password = p.UserPass ?? "";
      UseKey.IsChecked = p.UserPrivateKeyEnabled;
      KeyPath.Text = p.UserPrivateKeyPath;
      Passphrase.Password = p.UserPrivateKeyPassword ?? "";
      UseSsh.IsChecked = p.UseSSHExeEnabled;
      Upload.Text = p.RemoteDeployBasePath;
      DotNet.Text = p.RemoteDotNetPath;
      DebuggerFolder.Text = p.RemoteVsDbgRootPath;
      Gui.IsChecked = p.RemoteDebugDisplayGui;
      Display.Text = p.RemoteDebugDisplayNumber;

      RefreshLabels();
    }

    /// <summary>Set selected profile as 'active'.</summary>
    /// <param name="sender">Source of the routed event.</param>
    /// <param name="e">Routed event data.</param>
    private void SetActive(object sender, RoutedEventArgs e)
    {
      if (Repository.CredentialName(_editing.Id) != null)
      {
        try
        {
          var credentials = Repository.CredentialsFor(_editing.Id, _draft);
          if (!_solution.Approve(_editing, credentials, message => MessageBox.Show(this, message,
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes))
            return;
        }
        catch (Exception ex)
        {
          Error(ex);
          return;
        }
      }

      _draft.ActiveProfileId = _editing.Id;
      SelectionNotice.Visibility = Visibility.Collapsed;
      RefreshLabels();
    }

    private void ShowProfiles(RemoteProfile selected)
    {
      _editing = null;
      Sidebar.Items.Clear();

      foreach (var p in AllProfiles)
        Sidebar.Items.Add(new ListBoxItem { Tag = p });

      Sidebar.SelectedIndex = AllProfiles.ToList().IndexOf(selected);
    }
  }
}
