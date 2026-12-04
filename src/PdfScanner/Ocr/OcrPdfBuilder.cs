using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using InteropDotNet;
using Tesseract;

namespace PdfScanner.Ocr;

public sealed record OcrProgress(int Page, int TotalPages, string Message);

/// <summary>
/// Runs Tesseract over the page images and writes a single searchable PDF –
/// each page is the scanned image with an invisible, selectable text layer on top.
/// </summary>
public static class OcrPdfBuilder
{
    static OcrPdfBuilder()
    {
        // The Tesseract package deploys its native DLLs into an "x64" folder next
        // to the executable; point the loader at the base directory so it finds them
        // regardless of the current working directory.
        try
        {
            LibraryLoader.Instance.CustomSearchPath = AppContext.BaseDirectory;
        }
        catch
        {
            // not fatal – the default probing usually finds them
        }
    }

    public static void Build(
        IReadOnlyList<string> imagePaths,
        string outputPdfPath,
        string languages,
        bool autoRotate,
        IProgress<OcrProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (imagePaths.Count == 0)
            throw new InvalidOperationException("There are no pages to save.");

        string dataDir = TessdataManager.DataDirectory;
        TessdataManager.EnsurePdfFont();

        string fullOutput = Path.GetFullPath(outputPdfPath);
        string outputDir = Path.GetDirectoryName(fullOutput)!;
        Directory.CreateDirectory(outputDir);

        // The PDF renderer always appends ".pdf" to the base name it is given.
        string outputBase = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(fullOutput));
        string produced = outputBase + ".pdf";

        bool useOsd = autoRotate && TessdataManager.HasOrientationData;

        using (var engine = new TesseractEngine(dataDir, languages, EngineMode.Default))
        {
            engine.DefaultPageSegMode = useOsd ? PageSegMode.AutoOsd : PageSegMode.Auto;

            using var renderer = ResultRenderer.CreatePdfRenderer(outputBase, dataDir, textonly: false);
            using (renderer.BeginDocument(Path.GetFileNameWithoutExtension(fullOutput)))
            {
                for (int i = 0; i < imagePaths.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    progress?.Report(new OcrProgress(
                        i + 1, imagePaths.Count,
                        $"Running OCR on page {i + 1} of {imagePaths.Count}…"));

                    using Pix pix = Pix.LoadFromFile(imagePaths[i]);
                    using Page page = engine.Process(pix);

                    // Force the recognition to complete before adding the page.
                    _ = page.GetText();

                    if (!renderer.AddPage(page))
                        throw new InvalidOperationException($"Failed to add page {i + 1} to the PDF.");
                }
            }
        }

        if (!string.Equals(produced, fullOutput, StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(fullOutput))
                File.Delete(fullOutput);
            File.Move(produced, fullOutput);
        }

        if (!File.Exists(fullOutput) || new FileInfo(fullOutput).Length == 0)
            throw new InvalidOperationException("The PDF was not created.");

        progress?.Report(new OcrProgress(imagePaths.Count, imagePaths.Count, "Finished."));
    }

    /// <summary>Extract the plain recognised text of every page (used by --self-test).</summary>
    public static IReadOnlyList<string> ReadText(
        IReadOnlyList<string> imagePaths,
        string languages)
    {
        var texts = new List<string>();
        using var engine = new TesseractEngine(TessdataManager.DataDirectory, languages, EngineMode.Default);
        foreach (string path in imagePaths)
        {
            using Pix pix = Pix.LoadFromFile(path);
            using Page page = engine.Process(pix);
            texts.Add(page.GetText());
        }

        return texts;
    }
}
