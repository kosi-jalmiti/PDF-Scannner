using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;

namespace PdfScanner.Imaging;

/// <summary>
/// Turns the pages of an existing PDF into PNG page images (via PDFium / Docnet)
/// so they can join the working set alongside freshly scanned pages – this is
/// what makes "bind several PDFs into one" possible.
/// </summary>
[SupportedOSPlatform("windows")]
public static class PdfRasterizer
{
    public static IReadOnlyList<string> ImportAsPages(
        string pdfPath,
        string outputDir,
        int dpi,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDir);
        double scale = Math.Max(0.5, dpi / 72.0);

        var pages = new List<string>();

        using IDocReader reader = DocLib.Instance.GetDocReader(
            pdfPath, new PageDimensions(scale));

        int count = reader.GetPageCount();
        string stem = SafeStem(Path.GetFileNameWithoutExtension(pdfPath));

        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"Reading “{stem}” – page {i + 1} of {count}…");

            using IPageReader page = reader.GetPageReader(i);
            int width = page.GetPageWidth();
            int height = page.GetPageHeight();
            byte[] bgra = page.GetImage(); // 32-bit BGRA, tightly packed

            string dest = Path.Combine(
                outputDir,
                $"pdf_{DateTime.Now:yyyyMMdd_HHmmss}_{i:D3}_{Guid.NewGuid():N}.png");
            SaveBgraAsPng(bgra, width, height, dpi, dest);
            pages.Add(dest);
        }

        return pages;
    }

    /// <summary>Number of pages in a PDF (0 if it cannot be opened).</summary>
    public static int CountPages(string pdfPath)
    {
        try
        {
            using IDocReader reader = DocLib.Instance.GetDocReader(pdfPath, new PageDimensions(1.0));
            return reader.GetPageCount();
        }
        catch
        {
            return 0;
        }
    }

    private static void SaveBgraAsPng(byte[] bgra, int width, int height, int dpi, string destination)
    {
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("The PDF page has no printable area.");

        using var argb = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = argb.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = width * 4;
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(bgra, y * rowBytes, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
            }
        }
        finally
        {
            argb.UnlockBits(data);
        }

        // Composite onto white – PDF pages with no background render transparent.
        using var flat = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        flat.SetResolution(dpi, dpi);
        using (var g = Graphics.FromImage(flat))
        {
            g.Clear(Color.White);
            g.DrawImageUnscaled(argb, 0, 0);
        }

        flat.Save(destination, ImageFormat.Png);
    }

    private static string SafeStem(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "document" : name;
    }
}
