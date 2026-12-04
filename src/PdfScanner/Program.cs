using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PdfScanner.App;
using PdfScanner.UI;

namespace PdfScanner;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    private const int AttachParentProcess = -1;

    [STAThread]
    private static int Main(string[] args)
    {
        // Headless helper modes (used for diagnostics / CI):
        //   PdfScanner.exe --list-scanners
        //   PdfScanner.exe --self-test
        if (args.Length > 0)
        {
            try { AttachConsole(AttachParentProcess); } catch { /* no console to attach */ }

            return args[0].ToLowerInvariant() switch
            {
                "--list-scanners" or "-l" => Diagnostics.ListScanners(),
                "--self-test" or "-t" => Diagnostics.SelfTest(),
                "--ui-shot" => Diagnostics.UiShot(args),
                "--ui-shot-dialog" => Diagnostics.UiShotDialog(args),
                "--compose" => Diagnostics.Compose(args),
                _ => Diagnostics.PrintUsage(),
            };
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); } catch { /* older OS */ }

        Application.ThreadException += (_, e) => ErrorBox.Show("Unexpected error", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ErrorBox.Show("Unexpected error", e.ExceptionObject as Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        try
        {
            Workspace.SweepOldSessions();
            using var form = new MainForm();
            Application.Run(form);
        }
        finally
        {
            Workspace.CleanupCurrentSession();
        }

        return 0;
    }
}
