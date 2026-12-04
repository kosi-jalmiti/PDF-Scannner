using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PdfScanner.UI;

/// <summary>
/// Small "saved" confirmation shown after writing a PDF, with one-click actions
/// to open the file itself or reveal it (pre-selected) in its folder.
/// </summary>
internal static class SaveCompleteDialog
{
    public static void Show(IWin32Window owner, string filePath, string summary)
    {
        using Form form = Build(filePath, summary);
        form.ShowDialog(owner);
    }

    /// <summary>Constructs the dialog without showing it (used by Show, and by --ui-shot-dialog).</summary>
    internal static Form Build(string filePath, string summary)
    {
        var form = new Form
        {
            Text = "PDF Scanner",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowIcon = false,
            ShowInTaskbar = false,
            ClientSize = new Size(440, 156),
            Font = new Font("Segoe UI", 9F),
        };

        var message = new Label
        {
            Text = summary,
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(16, 16, 16, 0),
        };

        var openFile = new Button { Text = "Open PDF", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        var openFolder = new Button { Text = "Open containing folder", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };

        openFile.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "Could not open the file.\n\n" + ex.Message,
                    "Open", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        openFolder.Click += (_, _) =>
        {
            try
            {
                OpenContainingFolder(filePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "Could not open the folder.\n\n" + ex.Message,
                    "Open", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(16, 8, 16, 8),
            WrapContents = false,
        };
        buttons.Controls.Add(openFile);
        buttons.Controls.Add(openFolder);
        buttons.Controls.Add(close);

        form.Controls.Add(message);
        form.Controls.Add(buttons);
        form.AcceptButton = openFile;
        form.CancelButton = close;

        return form;
    }

    /// <summary>Opens Explorer with the given file pre-selected and visible in the listing.</summary>
    public static void OpenContainingFolder(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);

        if (File.Exists(fullPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{fullPath}\"")
            {
                UseShellExecute = true,
            });
        }
        else
        {
            // Fall back to just opening the folder if the file is gone.
            string? dir = Path.GetDirectoryName(fullPath);
            if (dir is not null && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
    }
}
