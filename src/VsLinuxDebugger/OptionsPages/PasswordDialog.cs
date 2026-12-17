using System.Windows.Forms;
using Microsoft.VisualStudio.Shell;

namespace Xeno.VsLinuxDebug.OptionsPages
{
  internal static class PasswordDialog
  {
    public static void Edit(OptionsPage options)
    {
      ThreadHelper.ThrowIfNotOnUIThread();
      using var dialog = new Form
      {
        Text = "Linux Debugger SSH passwords",
        FormBorderStyle = FormBorderStyle.FixedDialog,
        StartPosition = FormStartPosition.CenterParent,
        MinimizeBox = false,
        MaximizeBox = false,
        ShowInTaskbar = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(12)
      };

      var fields = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
      dialog.Controls.Add(fields);

      TextBox AddPassword(string label, string value)
      {
        fields.Controls.Add(new Label { Text = label, AutoSize = true });
        var box = new TextBox { UseSystemPasswordChar = true, Width = 320, Text = value };
        fields.Controls.Add(box);
        return box;
      }

      var password = AddPassword("SSH user password", options.UserPass);
      var passphrase = AddPassword("Private key passphrase", options.UserPrivateKeyPassword);
      var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
      var save = new Button { Text = "Save", DialogResult = DialogResult.OK };
      var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };

      buttons.Controls.AddRange(new Control[] { save, cancel });
      fields.Controls.Add(buttons);
      dialog.AcceptButton = save;
      dialog.CancelButton = cancel;

      if (dialog.ShowDialog() == DialogResult.OK)
      {
        options.UserPass = password.Text;
        options.UserPrivateKeyPassword = passphrase.Text;
        options.SaveSettingsToStorage();
      }
    }
  }
}
