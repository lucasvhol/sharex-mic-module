using System;
using System.Drawing;
using System.Windows.Forms;

namespace ShareXMic.Patcher;

internal sealed class PatcherForm : Form
{
    private readonly TextBox path = new() { Dock = DockStyle.Fill };
    internal int ExitCode { get; private set; }

    internal PatcherForm(string selected)
    {
        Text = "ShareX Microphone Patcher";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(590, 145);
        MinimumSize = new Size(560, 190);
        StartPosition = FormStartPosition.CenterScreen;

        if (selected != null) path.Text = selected;
        else
        {
            try { path.Text = ShareXInstallation.Resolve(null); }
            catch (Exception) { }
        }

        var layout = new TableLayoutPanel { ColumnCount = 2, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = new Label { Text = "ShareX installation directory", AutoSize = true };
        layout.Controls.Add(label, 0, 0);
        layout.SetColumnSpan(label, 2);
        layout.Controls.Add(path, 0, 1);
        var browse = new Button { Text = "Browse…", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = path.Text, ShowNewFolderButton = false };
            if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.SelectedPath;
        };
        layout.Controls.Add(browse, 1, 1);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 14, 0, 0) };
        var apply = ActionButton("Apply Patch", Program.Operation.Apply);
        actions.Controls.Add(apply);
        actions.Controls.Add(ActionButton("Restore Original", Program.Operation.Restore));
        actions.Controls.Add(ActionButton("Check Status", Program.Operation.Check));
        layout.Controls.Add(actions, 0, 2);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = apply;
        Controls.Add(layout);
    }

    private Button ActionButton(string label, Program.Operation operation)
    {
        var button = new Button { Text = label, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        button.Click += (_, _) =>
        {
            Program.Result result;
            Cursor = Cursors.WaitCursor;
            try { result = Program.Run(operation, path.Text); }
            finally { Cursor = Cursors.Default; }
            ExitCode = result.ExitCode;
            MessageBox.Show(this, result.Message, Text, MessageBoxButtons.OK,
                ExitCode == 2 ? MessageBoxIcon.Error : MessageBoxIcon.Information);
            Close();
        };
        return button;
    }
}
