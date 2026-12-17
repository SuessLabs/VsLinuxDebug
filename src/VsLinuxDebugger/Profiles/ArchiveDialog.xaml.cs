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
      else if (Protection.Visibility == Visibility.Visible && Confirmation.Visibility == Visibility.Visible &&
        (string.IsNullOrWhiteSpace(Secret) || Secret.Length < 12 || Secret != Repeat.Password))
        MessageBox.Show(this, "Enter matching passphrases of at least 12 characters.");
      else
        DialogResult = true;
    }

    private void UpdateMode(object sender, RoutedEventArgs e)
    {
      bool encrypt = IncludeKeys.IsChecked == true || IncludePasswords.IsChecked == true;
      Protection.Visibility = encrypt ? Visibility.Visible : Visibility.Collapsed;

      Notice.Text = encrypt
        ? "The entire JSON archive will be encrypted. Use a new passphrase of at least 12 characters. You’ll need it to import."
        : "This JSON file will be readable by anyone who has it.";
    }
  }
}
