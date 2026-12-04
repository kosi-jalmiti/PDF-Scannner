using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Versioning;

namespace PdfScanner.Imaging;

/// <summary>
/// Small helpers around System.Drawing for the page images. Windows-only.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ImageOps
{
    private const int FallbackDpi = 200;

    /// <summary>Re-encode any image file as a PNG, stamping the given DPI.</summary>
    public static void ReencodeAsPng(string sourcePath, string destinationPath, int dpi)
    {
        using Bitmap detached = LoadDetached(sourcePath);
        if (dpi > 0)
            detached.SetResolution(dpi, dpi);
        detached.Save(destinationPath, ImageFormat.Png);
    }

    /// <summary>
    /// Import an existing image file into the working set as one or more PNG pages
    /// (multi-page TIFFs are split into separate pages).
    /// </summary>
    public static IReadOnlyList<string> ImportAsPages(string sourcePath, string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var pages = new List<string>();

        using var image = Image.FromFile(sourcePath);
        Guid[] dimensions = image.FrameDimensionsList;
        var frameDimension = new FrameDimension(dimensions.Length > 0 ? dimensions[0] : FrameDimension.Page.Guid);
        int frameCount = SafeGetFrameCount(image, frameDimension);

        float dpiX = image.HorizontalResolution >= 50 ? image.HorizontalResolution : FallbackDpi;
        float dpiY = image.VerticalResolution >= 50 ? image.VerticalResolution : FallbackDpi;

        for (int frame = 0; frame < frameCount; frame++)
        {
            if (frameCount > 1)
                image.SelectActiveFrame(frameDimension, frame);

            using var bitmap = new Bitmap(image);
            bitmap.SetResolution(dpiX, dpiY);

            string dest = Path.Combine(
                outputDir,
                $"import_{DateTime.Now:yyyyMMdd_HHmmss}_{frame:D3}_{Guid.NewGuid():N}.png");
            bitmap.Save(dest, ImageFormat.Png);
            pages.Add(dest);
        }

        return pages;
    }

    /// <summary>Rotate the image file in place, keeping its DPI.</summary>
    public static void Rotate(string path, RotateFlipType how)
    {
        float dpiX, dpiY;
        using (var probe = Image.FromFile(path))
        {
            dpiX = probe.HorizontalResolution;
            dpiY = probe.VerticalResolution;
        }

        using Bitmap detached = LoadDetached(path);
        detached.RotateFlip(how);
        if (dpiX > 0 && dpiY > 0)
            detached.SetResolution(dpiX, dpiY);
        detached.Save(path, ImageFormat.Png);
    }

    /// <summary>A downscaled copy for the thumbnail strip / preview.</summary>
    public static Bitmap MakeThumbnail(string path, int maxWidth, int maxHeight)
    {
        using var source = Image.FromFile(path);
        (int w, int h) = Fit(source.Width, source.Height, maxWidth, maxHeight);

        var thumb = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(thumb))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, w, h);
        }

        return thumb;
    }

    /// <summary>A full-size detached copy for the preview pane (file left unlocked).</summary>
    public static Image LoadForPreview(string path) => LoadDetached(path);

    /// <summary>
    /// Ensure a JPEG version of the given image exists in <paramref name="outputDir"/>,
    /// preserving the DPI. Used for the (no-OCR) image-only PDF path.
    /// </summary>
    public static string EnsureJpeg(string sourcePath, string outputDir, int quality = 82)
    {
        Directory.CreateDirectory(outputDir);
        string dest = Path.Combine(
            outputDir,
            Path.GetFileNameWithoutExtension(sourcePath) + ".jpg");

        float dpiX, dpiY;
        using (var probe = Image.FromFile(sourcePath))
        {
            dpiX = probe.HorizontalResolution >= 50 ? probe.HorizontalResolution : FallbackDpi;
            dpiY = probe.VerticalResolution >= 50 ? probe.VerticalResolution : FallbackDpi;
        }

        using Bitmap detached = LoadDetached(sourcePath);
        detached.SetResolution(dpiX, dpiY);

        ImageCodecInfo encoder = GetEncoder(ImageFormat.Jpeg);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
        detached.Save(dest, encoder, parameters);

        return dest;
    }

    // ------------------------------------------------------------------

    internal static Bitmap LoadDetached(string path)
    {
        // new Bitmap(path) keeps the file locked for the lifetime of the object.
        // Copy the pixels into a standalone bitmap and release the file handle.
        using var fromFile = new Bitmap(path);
        var copy = new Bitmap(fromFile.Width, fromFile.Height, PixelFormat.Format24bppRgb);
        copy.SetResolution(fromFile.HorizontalResolution, fromFile.VerticalResolution);
        using (var g = Graphics.FromImage(copy))
        {
            g.Clear(Color.White);
            g.DrawImageUnscaled(fromFile, 0, 0);
        }

        return copy;
    }

    private static int SafeGetFrameCount(Image image, FrameDimension dimension)
    {
        try
        {
            return Math.Max(1, image.GetFrameCount(dimension));
        }
        catch
        {
            return 1;
        }
    }

    private static (int w, int h) Fit(int width, int height, int maxWidth, int maxHeight)
    {
        double scale = Math.Min((double)maxWidth / width, (double)maxHeight / height);
        if (scale >= 1.0)
            return (width, height);

        return (Math.Max(1, (int)Math.Round(width * scale)),
                Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static ImageCodecInfo GetEncoder(ImageFormat format)
    {
        foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
        {
            if (codec.FormatID == format.Guid)
                return codec;
        }

        throw new InvalidOperationException($"No encoder found for {format}.");
    }
}
