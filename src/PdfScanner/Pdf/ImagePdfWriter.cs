using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PdfScanner.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PdfScanner.Pdf;

/// <summary>
/// Writes the page images straight into a PDF with no OCR – one image per page,
/// each page sized to the image's physical dimensions (pixels / DPI).
/// </summary>
public static class ImagePdfWriter
{
    public static void Write(
        IReadOnlyList<string> imagePaths,
        string outputPdfPath,
        string scratchDir,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (imagePaths.Count == 0)
            throw new InvalidOperationException("There are no pages to save.");

        Directory.CreateDirectory(scratchDir);

        using var document = new PdfDocument();
        document.Info.Title = Path.GetFileNameWithoutExtension(outputPdfPath);
        document.Info.Creator = "PDF Scanner";

        for (int i = 0; i < imagePaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"Adding page {i + 1} of {imagePaths.Count}…");

            // PdfSharp embeds JPEGs losslessly (DCTDecode); feed it one.
            string jpeg = ImageOps.EnsureJpeg(imagePaths[i], scratchDir);

            using XImage image = XImage.FromFile(jpeg);
            double dpiX = image.HorizontalResolution >= 50 ? image.HorizontalResolution : 200;
            double dpiY = image.VerticalResolution >= 50 ? image.VerticalResolution : 200;

            double widthPt = image.PixelWidth / dpiX * 72.0;
            double heightPt = image.PixelHeight / dpiY * 72.0;

            PdfPage page = document.AddPage();
            page.Width = XUnit.FromPoint(widthPt);
            page.Height = XUnit.FromPoint(heightPt);

            using XGraphics gfx = XGraphics.FromPdfPage(page);
            gfx.DrawImage(image, 0, 0, widthPt, heightPt);
        }

        document.Save(outputPdfPath);

        if (!File.Exists(outputPdfPath) || new FileInfo(outputPdfPath).Length == 0)
            throw new InvalidOperationException("The PDF was not created.");

        progress?.Report("Finished.");
    }
}
