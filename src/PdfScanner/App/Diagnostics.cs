using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using PdfScanner.Imaging;
using PdfScanner.Ocr;
using PdfScanner.Pdf;
using PdfScanner.Scanning;
using PdfScanner.UI;

namespace PdfScanner.App;

/// <summary>Headless commands for troubleshooting and smoke-testing the pipeline.</summary>
internal static class Diagnostics
{
    public static int PrintUsage()
    {
        Console.WriteLine(
            """
            PDF Scanner

            Run with no arguments to open the application window.

              --list-scanners     List the WIA scanners Windows can see.
              --self-test         Generate a test image, OCR it, write a searchable
                                  PDF + an image-only PDF, then re-import and merge them.
              --ui-shot <path>    Render the main window to a PNG (no display needed).
              --ui-shot-dialog <path>  Render the "saved" dialog to a PNG.
              --help              Show this message.
            """);
        return 0;
    }

    /// <summary>--compose base.png add.png out.png : run "add to previous page" on files.</summary>
    public static int Compose(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("usage: --compose <base.png> <add.png> <out.png>");
            return 2;
        }

        try
        {
            foreach (string p in new[] { args[1], args[2] })
            {
                using Bitmap bmp = ImageOps.LoadDetached(p);
                Console.WriteLine($"{Path.GetFileName(p)}: {bmp.Width}x{bmp.Height} @ {bmp.HorizontalResolution:F0} dpi, " +
                                  $"content = {PageCompositor.FindContentBounds(bmp)?.ToString() ?? "none"}");
            }

            File.Copy(args[1], args[3], overwrite: true);
            string addCopy = args[3] + ".add.png";
            File.Copy(args[2], addCopy, overwrite: true);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool ok = PageCompositor.AppendContent(args[3], addCopy);
            File.Delete(addCopy);
            using Bitmap result = ImageOps.LoadDetached(args[3]);
            Console.WriteLine($"appended={ok} in {sw.ElapsedMilliseconds} ms -> {result.Width}x{result.Height}, " +
                              $"content = {PageCompositor.FindContentBounds(result)}");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("COMPOSE ERROR: " + ex);
            return 1;
        }
    }

    public static int UiShotDialog(string[] args)
    {
        string path = args.Length > 1
            ? args[1]
            : Path.Combine(Path.GetTempPath(), "PdfScanner_ui_dialog.png");

        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using Form form = SaveCompleteDialog.Build(
                @"C:\Users\Example\Documents\Scan_2026-09-01_1200.pdf",
                "Saved 3 page(s) to:\nC:\\Users\\Example\\Documents\\Scan_2026-09-01_1200.pdf");
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(0, 0);
            form.ShowInTaskbar = false;

            form.Shown += (_, _) =>
            {
                var timer = new System.Windows.Forms.Timer { Interval = 600 };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    try
                    {
                        using var bitmap = new Bitmap(form.Width, form.Height);
                        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                        bitmap.Save(path, ImageFormat.Png);
                        Console.WriteLine("Wrote " + path);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("capture failed: " + ex.Message);
                    }
                    finally
                    {
                        form.Close();
                    }
                };
                timer.Start();
            };

            Application.Run(form);
            return File.Exists(path) ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UI-SHOT-DIALOG ERROR: " + ex);
            return 1;
        }
    }

    public static int UiShot(string[] args)
    {
        string path = args.Length > 1
            ? args[1]
            : Path.Combine(Path.GetTempPath(), "PdfScanner_ui.png");

        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool withSamplePages = args.Contains("--with-pages");

            var form = new MainForm { Size = new Size(1200, 820), StartPosition = FormStartPosition.Manual };
            form.Location = new Point(0, 0);

            form.Shown += (_, _) =>
            {
                if (withSamplePages)
                {
                    string dir = Path.Combine(Path.GetTempPath(), "PdfScanner_uishot_" + Guid.NewGuid().ToString("N")[..8]);
                    Directory.CreateDirectory(dir);
                    var samples = new List<string>();
                    string[] captions =
                    {
                        "Invoice #1042 — Acme Supplies",
                        "Delivery note — 3 pallets received",
                        "Signed contract, page 3 of 3",
                    };
                    foreach (string caption in captions)
                    {
                        string p = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".png");
                        RenderTextImage(caption, p);
                        samples.Add(p);
                    }

                    form.ImportPagesForShot(samples);
                }

                var timer = new System.Windows.Forms.Timer { Interval = 2500 };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    try
                    {
                        using var bitmap = new Bitmap(form.Width, form.Height);
                        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                        bitmap.Save(path, ImageFormat.Png);
                        Console.WriteLine("Wrote " + path);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("capture failed: " + ex.Message);
                    }
                    finally
                    {
                        form.Close();
                    }
                };
                timer.Start();
            };

            Application.Run(form);
            Workspace.CleanupCurrentSession();
            return File.Exists(path) ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UI-SHOT ERROR: " + ex);
            return 1;
        }
    }

    public static int ListScanners()
    {
        try
        {
            List<ScannerInfo> scanners = RunSta(WiaScanner.ListScanners);
            if (scanners.Count == 0)
            {
                Console.WriteLine("No scanners found.");
                return 1;
            }

            Console.WriteLine($"{scanners.Count} scanner(s):");
            foreach (ScannerInfo s in scanners)
                Console.WriteLine($"  {s.Name}\n    {s.Id}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Failed to enumerate scanners: " + ex.Message);
            return 1;
        }
    }

    public static int SelfTest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "PdfScanner_selftest_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        Console.WriteLine("Working folder: " + dir);

        try
        {
            TessdataManager.Initialize();
            Console.WriteLine("Tesseract data: " + TessdataManager.DataDirectory);
            Console.WriteLine("Languages installed: " + string.Join(", ", TessdataManager.InstalledLanguages()));

            const string sentence = "The quick brown fox jumps over the lazy dog 0123456789";
            string imagePath = Path.Combine(dir, "page1.png");
            RenderTextImage(sentence, imagePath);
            Console.WriteLine("Rendered test image: " + imagePath);

            var images = new[] { imagePath };

            IReadOnlyList<string> text = OcrPdfBuilder.ReadText(images, "eng");
            string recognised = text[0].Replace("\n", " ").Trim();
            Console.WriteLine("OCR result: " + recognised);

            int hits = 0;
            foreach (string word in new[] { "quick", "brown", "fox", "lazy", "dog" })
                if (recognised.Contains(word, StringComparison.OrdinalIgnoreCase))
                    hits++;
            Console.WriteLine($"Recognised {hits}/5 key words.");

            string searchablePdf = Path.Combine(dir, "searchable.pdf");
            OcrPdfBuilder.Build(images, searchablePdf, "eng", autoRotate: false,
                new ConsoleProgress(), CancellationToken.None);
            Report("Searchable PDF", searchablePdf);

            string imagePdf = Path.Combine(dir, "image-only.pdf");
            ImagePdfWriter.Write(images, imagePdf, Path.Combine(dir, "jpg"),
                new Progress<string>(m => Console.WriteLine("  " + m)), CancellationToken.None);
            Report("Image-only PDF", imagePdf);

            // Bind the two PDFs back together (lossless merge).
            string mergedPdf = Path.Combine(dir, "merged.pdf");
            int mergedPages = PdfMerger.Merge(new[] { searchablePdf, imagePdf }, mergedPdf,
                new Progress<string>(m => Console.WriteLine("  " + m)), CancellationToken.None);
            Report($"Merged PDF ({mergedPages} pages)", mergedPdf);

            // Rasterise a PDF back into page images (the "Import PDF" path).
            IReadOnlyList<string> rasterised = PdfRasterizer.ImportAsPages(
                searchablePdf, Path.Combine(dir, "raster"), 150,
                new Progress<string>(m => Console.WriteLine("  " + m)), CancellationToken.None);
            Console.WriteLine($"Rasterised {rasterised.Count} page(s) from searchable.pdf");

            bool composited = CompositeTest(dir);

            bool ok = hits >= 3
                      && IsPdf(searchablePdf) && IsPdf(imagePdf) && IsPdf(mergedPdf)
                      && mergedPages == 2
                      && rasterised.Count == 1 && File.Exists(rasterised[0])
                      && composited;
            Console.WriteLine(ok ? "\nSELF-TEST PASSED" : "\nSELF-TEST FAILED");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SELF-TEST ERROR: " + ex);
            return 1;
        }
    }

    /// <summary>
    /// "Add next scan to previous page": a card front + a card back on two letter-size
    /// flatbed pages (the back with a scanner edge shadow) should end up as one page
    /// with the back placed under the front.
    /// </summary>
    private static bool CompositeTest(string dir)
    {
        const int dpi = 200, pageW = 1700, pageH = 2200;   // 8.5 x 11 in
        const int cardW = 680, cardH = 430;                 // 3.4 x 2.15 in
        Color frontColor = Color.FromArgb(70, 120, 200);
        Color backColor = Color.FromArgb(200, 90, 60);

        string MakePage(string name, Color fill, int cx, int cy, string caption, bool edgeShadow)
        {
            using var bmp = new Bitmap(pageW, pageH, PixelFormat.Format24bppRgb);
            bmp.SetResolution(dpi, dpi);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using var brush = new SolidBrush(fill);
                g.FillRectangle(brush, cx, cy, cardW, cardH);
                using var font = new Font("Arial", 40, GraphicsUnit.Pixel);
                g.DrawString(caption, font, Brushes.White, cx + 30, cy + 30);
                if (edgeShadow)
                {
                    g.FillRectangle(Brushes.DimGray, 0, 0, pageW, 4);       // lid shadow
                    g.FillRectangle(Brushes.Gray, pageW - 6, 0, 2, pageH);  // glass edge line
                }

                // dust specks scattered over the glass
                var rnd = new Random(name.Length);
                for (int i = 0; i < 40; i++)
                    g.FillEllipse(Brushes.Black, rnd.Next(pageW), rnd.Next(cy + cardH + 20, pageH), 4, 4);
            }

            string p = Path.Combine(dir, name);
            bmp.Save(p, ImageFormat.Png);
            return p;
        }

        string front = MakePage("card_front.png", frontColor, 60, 50, "FRONT", edgeShadow: false);
        string back = MakePage("card_back.png", backColor, 300, 900, "BACK", edgeShadow: true);

        bool appended = PageCompositor.AppendContent(front, back);
        using Bitmap result = ImageOps.LoadDetached(front);
        Rectangle? box = PageCompositor.FindContentBounds(result);

        // The back should sit under the front, left-aligned with it, a 1" gap below.
        int expectTop = 50 + cardH + dpi - 20; // content boxes carry ~1 cell (10 px) of margin each
        Color midBack = result.GetPixel(60 + cardW / 2, expectTop + cardH / 2 + 10);
        bool colourOk = Math.Abs(midBack.R - backColor.R) < 20 &&
                        Math.Abs(midBack.G - backColor.G) < 20 &&
                        Math.Abs(midBack.B - backColor.B) < 20;
        bool sizeOk = result.Width == pageW && result.Height == pageH;
        bool boundsOk = box is Rectangle r && r.Bottom > expectTop + cardH && r.Bottom < expectTop + cardH + 60;

        Console.WriteLine(
            $"Composite (ID card front+back): appended={appended} size={result.Width}x{result.Height} " +
            $"bounds={box} backColourAt={midBack.R},{midBack.G},{midBack.B}  {front}");
        return appended && colourOk && sizeOk && boundsOk;
    }

    private static void Report(string label, string path)
    {
        var info = new FileInfo(path);
        Console.WriteLine($"{label}: {(info.Exists ? info.Length + " bytes" : "MISSING")}  {path}");
    }

    private static bool IsPdf(string path)
    {
        if (!File.Exists(path))
            return false;

        Span<byte> head = stackalloc byte[5];
        using FileStream fs = File.OpenRead(path);
        return fs.Read(head) == 5 &&
               head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F' && head[4] == '-';
    }

    private static void RenderTextImage(string text, string path)
    {
        using var bitmap = new Bitmap(1650, 400, PixelFormat.Format24bppRgb);
        bitmap.SetResolution(200, 200);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.HighQuality;
            using var font = new Font("Arial", 36, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString(text, font, Brushes.Black, new RectangleF(40, 40, 1570, 320));
        }

        bitmap.Save(path, ImageFormat.Png);
    }

    private static T RunSta<T>(Func<T> func)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = func(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (error is not null)
            throw error;
        return result;
    }

    private sealed class ConsoleProgress : IProgress<OcrProgress>
    {
        public void Report(OcrProgress value) => Console.WriteLine("  " + value.Message);
    }
}
