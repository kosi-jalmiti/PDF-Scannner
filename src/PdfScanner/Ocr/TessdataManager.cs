using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;

namespace PdfScanner.Ocr;

/// <summary>
/// Locates and, when needed, downloads Tesseract's data files:
///   * &lt;lang&gt;.traineddata  – the OCR model(s)
///   * osd.traineddata           – orientation / script detection
///   * pdf.ttf                   – the invisible font used for the PDF text layer
///
/// Files that ship next to the executable are copied into a writable per-user
/// folder on first run so that extra languages can be added later.
/// </summary>
public static class TessdataManager
{
    private const string FastModelBaseUrl =
        "https://github.com/tesseract-ocr/tessdata_fast/raw/main/";

    private const string PdfFontUrl =
        "https://github.com/tesseract-ocr/tesseract/raw/main/tessdata/pdf.ttf";

    private static readonly string BundledDir =
        Path.Combine(AppContext.BaseDirectory, "tessdata");

    /// <summary>The directory Tesseract is pointed at.</summary>
    public static string DataDirectory { get; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PdfScanner", "tessdata");

    /// <summary>Copy bundled data into the writable folder and make sure pdf.ttf is present.</summary>
    public static void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);

        if (Directory.Exists(BundledDir))
        {
            foreach (string source in Directory.GetFiles(BundledDir))
            {
                string dest = Path.Combine(DataDirectory, Path.GetFileName(source));
                if (!File.Exists(dest))
                    File.Copy(source, dest);
            }
        }

        EnsurePdfFont();
    }

    public static void EnsurePdfFont()
    {
        string dest = Path.Combine(DataDirectory, "pdf.ttf");
        if (File.Exists(dest) && new FileInfo(dest).Length > 200)
            return;

        string? bundled = Path.Combine(BundledDir, "pdf.ttf");
        if (File.Exists(bundled))
        {
            File.Copy(bundled, dest, overwrite: true);
            return;
        }

        Download(PdfFontUrl, dest);
    }

    public static bool HasOrientationData =>
        File.Exists(Path.Combine(DataDirectory, "osd.traineddata"));

    public static bool IsLanguageInstalled(string language) =>
        File.Exists(Path.Combine(DataDirectory, language + ".traineddata"));

    /// <summary>Installed OCR languages (excludes the osd helper).</summary>
    public static IReadOnlyList<string> InstalledLanguages()
    {
        if (!Directory.Exists(DataDirectory))
            return Array.Empty<string>();

        return Directory.GetFiles(DataDirectory, "*.traineddata")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null &&
                           !name.Equals("osd", StringComparison.OrdinalIgnoreCase))
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Download a language model from the tessdata_fast repository.</summary>
    public static void DownloadLanguage(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
            throw new ArgumentException("Language code is required.", nameof(language));

        string dest = Path.Combine(DataDirectory, language + ".traineddata");
        Download(FastModelBaseUrl + Uri.EscapeDataString(language) + ".traineddata", dest);
    }

    private static void Download(string url, string destinationPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PdfScanner/1.0");

        using HttpResponseMessage response =
            http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();

        if (!response.IsSuccessStatusCode)
        {
            throw new IOException(
                $"Download failed ({(int)response.StatusCode} {response.ReasonPhrase}).{Environment.NewLine}{url}");
        }

        string temp = destinationPath + ".part";
        using (Stream network = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
        using (var file = File.Create(temp))
        {
            network.CopyTo(file);
        }

        if (new FileInfo(temp).Length == 0)
        {
            File.Delete(temp);
            throw new IOException($"Downloaded file was empty.{Environment.NewLine}{url}");
        }

        if (File.Exists(destinationPath))
            File.Delete(destinationPath);
        File.Move(temp, destinationPath);
    }
}
