using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PdfScanner.UI;

/// <summary>
/// Lets the user put a set of files into the order they want before they are
/// combined. Returns null if cancelled.
/// </summary>
internal static class FileOrderDialog
{
    public static List<string>? Arrange(IWin32Window owner, IReadOnlyList<string> paths)
    {
        using var form = new Form
        {
            Text = "Arrange files",
            FormBorderStyle = FormBorderStyle.Sizable,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(560, 360),
            MinimumSize = new Size(460, 280),
            Font = new Font("Segoe UI", 9F),
        };

        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            SelectionMode = SelectionMode.One,
            Margin = new Padding(12),
        };
        foreach (string p in paths)
            list.Items.Add(p);
        if (list.Items.Count > 0)
            list.SelectedIndex = 0;

        var listHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 8) };
        listHost.Controls.Add(list);

        var hint = new Label
        {
            Dock = DockStyle.Top,
            Height = 34,
            Text = "Pages are combined top-to-bottom. Use the buttons to reorder.",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 0, 0),
        };

        var up = new Button { Text = "Move up", AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        var down = new Button { Text = "Move down", AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        var remove = new Button { Text = "Remove", AutoSize = true };
        var ok = new Button { Text = "Combine", DialogResult = DialogResult.OK, AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };

        void Move(int delta)
        {
            int i = list.SelectedIndex;
            int j = i + delta;
            if (i < 0 || j < 0 || j >= list.Items.Count)
                return;

            object item = list.Items[i];
            list.Items.RemoveAt(i);
            list.Items.Insert(j, item);
            list.SelectedIndex = j;
        }

        up.Click += (_, _) => Move(-1);
        down.Click += (_, _) => Move(1);
        remove.Click += (_, _) =>
        {
            if (list.SelectedIndex >= 0 && list.Items.Count > 1)
            {
                int i = list.SelectedIndex;
                list.Items.RemoveAt(i);
                list.SelectedIndex = Math.Min(i, list.Items.Count - 1);
            }
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(12, 8, 12, 8),
            WrapContents = false,
        };
        buttons.Controls.Add(up);
        buttons.Controls.Add(down);
        buttons.Controls.Add(remove);
        buttons.Controls.Add(new Panel { Width = 24 });
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);

        form.Controls.Add(listHost);
        form.Controls.Add(buttons);
        form.Controls.Add(hint);
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        list.Format += (_, e) => e.Value = Path.GetFileName((string)e.ListItem!);

        if (form.ShowDialog(owner) != DialogResult.OK || list.Items.Count == 0)
            return null;

        return list.Items.Cast<string>().ToList();
    }
}
