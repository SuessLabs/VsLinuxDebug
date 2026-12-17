using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VsLinuxDebugger.Profiles
{
  public partial class ArchiveDialog : Window
  {
    internal ArchiveDialog(IEnumerable<RemoteProfile> profiles)
    {
      InitializeComponent();
      if (profiles == null)
      {
        Title = "Import Profiles";
        Accept.Content = "Import";
        ExportOptions.Visibility = Confirmation.Visibility = Visibility.Collapsed;
        return;
      }

      foreach (var p in profiles)
      {
        var label = $"{p.Name}   ·   {p.UserName}@{p.HostIp}:{p.HostPort}";
        if (p.UserPrivateKeyEnabled)
          label += "\n" + p.UserPrivateKeyPath;

        Choices.Children.Add(new CheckBox
        {
          Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
          IsChecked = true,
          Tag = p,
          Margin = new Thickness(0, 4, 0, 4),
        });
      }

      UpdateMode(null, null);
    }

    internal string Secret => Pass.Password;

    internal RemoteProfile[] Selected => Choices.Children.OfType<CheckBox>()
      .Where(c => c.IsChecked == true).Select(c => (RemoteProfile)c.Tag).ToArray();

    private void Confirm(object sender, RoutedEventArgs e)
    {
      if (ExportOptions.Visibility == Visibility.Visible && Selected.Length == 0)
        MessageBox.Show(this, "Select at least one profile.");
      else if (ExportOptions.Visibility != Visibility.Visible || Protection.Visibility != Visibility.Visible)
        DialogResult = true;
      else if (Secret.Length == 0 && Repeat.Password.Length == 0)
      {
        var answer = MessageBox.Show(this,
          "Are you sure you want to export profiles unencrypted?\n\n" +
          "Anyone with access to the file can read the included passwords and private keys.",
          Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
          DialogResult = true;
      }
      else if (string.IsNullOrWhiteSpace(Secret) || Secret.Length < 12 || Secret != Repeat.Password)
        MessageBox.Show(this, "Enter matching passphrases of at least 12 characters.");
      else
        DialogResult = true;
    }

    private void UpdateMode(object sender, RoutedEventArgs e)
    {
      bool includeCredentials = IncludeKeys.IsChecked == true || IncludePasswords.IsChecked == true;
      Protection.Visibility = includeCredentials ? Visibility.Visible : Visibility.Collapsed;

      Notice.Text = includeCredentials
        ? "Encryption is optional. Enter a passphrase of at least 12 characters to encrypt the file, or leave both fields blank for plain text."
        : "This JSON file will be readable by anyone who has it.";
    }
  }
}
