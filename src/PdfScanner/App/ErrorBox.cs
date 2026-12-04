using System;
using System.Windows.Forms;

namespace PdfScanner.App;

internal static class ErrorBox
{
    public static void Show(string caption, Exception? ex)
    {
        string message = ex switch
        {
            null => "An unknown error occurred.",
            _ => ex.Message,
        };

        // Include the type + inner detail for anything that is not one of our own
        // already-friendly messages.
        if (ex is not null && ex.GetType().Namespace?.StartsWith("PdfScanner") != true)
        {
            message += Environment.NewLine + Environment.NewLine + ex.GetType().Name;
            if (ex.InnerException is not null)
                message += ": " + ex.InnerException.Message;
        }

        MessageBox.Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public static void Warn(string caption, string message) =>
        MessageBox.Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Info(string caption, string message) =>
        MessageBox.Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static bool Confirm(string caption, string message) =>
        MessageBox.Show(message, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question)
            == DialogResult.Yes;
}
