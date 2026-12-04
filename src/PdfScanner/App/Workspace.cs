using System;
using System.IO;

namespace PdfScanner.App;

/// <summary>
/// Owns the per-run scratch folder where scanned page images live until they are
/// written into a PDF. Everything here is disposable temp data.
/// </summary>
internal static class Workspace
{
    private static readonly string Root =
        Path.Combine(Path.GetTempPath(), "PdfScanner");

    private static string? _current;

    /// <summary>Folder for the current run. Created on first use.</summary>
    public static string Current
    {
        get
        {
            if (_current is null)
            {
                _current = Path.Combine(
                    Root,
                    $"session_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}");
                Directory.CreateDirectory(_current);
            }

            return _current;
        }
    }

    /// <summary>A fresh sub-folder inside the current session (e.g. for intermediate JPEGs).</summary>
    public static string SubFolder(string name)
    {
        string dir = Path.Combine(Current, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void CleanupCurrentSession()
    {
        if (_current is not null)
        {
            TryDeleteTree(_current);
            _current = null;
        }
    }

    /// <summary>Remove leftover session folders from previous runs / crashes.</summary>
    public static void SweepOldSessions()
    {
        try
        {
            if (!Directory.Exists(Root))
                return;

            foreach (string dir in Directory.GetDirectories(Root))
            {
                try
                {
                    // Anything older than a day is certainly abandoned.
                    if (DateTime.Now - Directory.GetLastWriteTime(dir) > TimeSpan.FromDays(1))
                        TryDeleteTree(dir);
                }
                catch
                {
                    // ignore a single stubborn folder
                }
            }
        }
        catch
        {
            // sweeping is best-effort
        }
    }

    public static void TryDeleteTree(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // best-effort
        }
    }

    public static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // best-effort
        }
    }
}
